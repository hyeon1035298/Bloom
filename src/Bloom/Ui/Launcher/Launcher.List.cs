using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The result list: refresh, render, selection (with the favorites row), running items.
internal sealed partial class Launcher
{
    internal bool IsResultList(ScrollViewer view) => view == scroll;

    // Only the main result list can be projected. Deferred rows and capture thumbnails need
    // a live view; virtual grids must have every cell and picture in the requested range.
    internal bool ReadyForPicture(FrameworkElement owner, double top, double bottom)
    {
        if (drawTo is not null || captureRead is not null) return false;
        // The picture lies over the whole window. What stands over the moving part must stay visible.
        if (actions.IsOpen || toast.IsVisible || past.IsVisible || blockMenu is not null || editLayer is not null) return false;
        foreach (var grid in grids)
        {
            if (!owner.IsAncestorOf(grid)) return false;
            double y = grid.TranslatePoint(default, owner).Y;
            if (!grid.ReadyForPicture(top - y, bottom - y)) return false;
        }
        return true;
    }

    // ── list ────────────────────────────────────────────────────────────────────────────────────
    // The last file list stays on screen during a lookup, but none of its rows answers to the new line.
    public ResultItem? Selected => FilesOnTheirWay ? null : grids.Count > 0 ? SelectedCell
        : inStrip && strip is { } st && stripSel < st.Items.Count ? st.Items[stripSel]
        : sel >= 0 && sel < rows.Count ? rows[sel].Item : null;

    private void PathReady(string full)
    {
        if (Dispatcher.HasShutdownStarted) return;
        Dispatcher.BeginInvoke(() =>
        {
            if (IsShowing && Mode == Mode.Root && PathInput.Expand(box.Text) == full) Refresh(true);
        }, System.Windows.Threading.DispatcherPriority.Background);
    }

    /// A start makes the old empty view's Run or web action stale. Keep actual files usable until the index is ready.
    internal void FileIndexChanged(bool ready)
    {
        if (!IsShowing) return;
        if (Mode == Mode.Files && (ready || emptyWords is not null)
            || ready && Mode == Mode.Root && lateFiles is null && Settings.Current.FilesInRoot && box.Text.Trim().Length >= 2)
            Refresh(true);
    }

    private void OnText()
    {
        placeholder.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (suppressText) return;
        if (Mode == Mode.Root && !recalling) recall.Typed(box.Text);
        if (takeBack is not null) typedSince = true;
        if (Mode is Mode.Chat)
        {
            ClosePast(); // typing goes on with the conversation behind the panel
            if (box.Text.Length == 0) quickTypedFor = null;
            else if (thread is not null && quickTypedFor is null)
            {
                quickTypedFor = Ai.T3Chats.QuestionId(thread) ?? "";
                HoldFolder();
            }
            if (thread is not null && box.Text.Length > 0) host.Chats.PreStart(thread); // typing: the process starts before Enter
            UpdateChrome();
            return;
        }
        if (hosted is not null) return; // the tool reads the line itself
        if (HomeEditing && Mode == Mode.Root && box.Text.Length > 0) EndHomeEdit(); // a letter typed is a search
        Refresh(false, typing: true);
    }

    /// The view built again: `keep`, the selection stays (`select`: on that item instead, for the caller to bring into
    /// view). A refresh of the same home keeps the scroll position even without a selected row.
    public void Refresh(bool keep, string? select = null, bool typing = false)
    {
        version++;
        // A line typed while another lookup was busy replaces both its queued successor and its timer.
        slowAgain = false;
        debounce.Stop();
        string text = box.Text;
        FitWorkspace();
        string? keepId = select ?? (keep ? Selected?.Id : null);
        switch (Mode)
        {
            case Mode.Root:
                var previous = typing && drawTo is null && Split == SplitShown ? sections : null;
                if (Split != SplitShown) SetColumns(); // the first letter typed, the last one taken away
                if (text.Length == 0 && ShowTried()) break;
                sections = Engine.Root(text);
                // the files that came for this line are drawn again with it, not asked for again: asked, they would leave
                // the list (and the row picked among them the selection) until Everything answered once more
                if (keep && lateFiles is { } files && lateFilesFor == text && Settings.Current.FilesInRoot) PutLate(files);
                else lateFiles = null;
                if (previous is null || !KeepSearch(previous))
                    Render(sections, keepId, keepScroll: keep && select is null && text.Length == 0, convert: true);
                if (lateFiles is null && Settings.Current.FilesInRoot && text.Trim().Length >= 2) debounce.Start();
                break;
            case Mode.Form:
                ShowForm();
                break;
            case Mode.Files:
                keepFile = keep;
                debounce.Start();
                work.Working = true;
                break;
            default:
                var spec = View(Mode);
                if (spec.Build is null) break;
                sections = spec.Build(text);
                if (Mode == Mode.Windows && keepId is not null && sections is [var windows] && windows.Items.Count > 0)
                {
                    // A newly opened foreground window may only arrive with the first fresh scan.
                    if (sel == 0 && windows.Items[0].Data is OpenWindow first && first.Handle == host.Clipboard?.LastForeground)
                        keepId = windows.Items[0].Id;
                    // A close may take several refreshes. Stay with the window until it goes, then its neighbour.
                    else if (!windows.Items.Exists(i => i.Id == keepId))
                        keepId = windows.Items[Math.Clamp(sel, 0, windows.Items.Count - 1)].Id;
                }
                else if (Mode == Mode.Notes && keepId is not null) keepId = NoteOrNeighbour(keepId);
                Render(sections, keepId, keepScroll: keep && spec.KeepScroll);
                if (Mode == Mode.Threads && ChatSearch.LongEnough(text)) debounce.Start();
                break;
        }
    }

    /// The view drawn again with row `id` selected, brought into view once laid out (one dragged to another place,
    /// RowReorder).
    public void RefreshTo(string id)
    {
        Refresh(true, id);
        Dispatcher.BeginInvoke(() =>
        {
            if (sel >= 0 && sel < rows.Count && rows[sel].Item?.Id == id) rows[sel].BringIntoView();
        }, System.Windows.Threading.DispatcherPriority.ContextIdle);
    }

    private bool slowBusy, slowAgain; // an Everything question is out; the text changed meanwhile (debounce)
    private Section? lateFiles; // the root's files as they came, for the line in lateFilesFor
    private string? lateFilesFor;
    private bool keepFile; // file search asked again for the same line (Refresh's keep): the chosen file stays chosen

    // Another letter often leaves the same list, especially when only the places to search remain. Keep the
    // laid-out rows, not their actions: asking, searching the web or finding files must use the new words.
    private bool KeepSearch(List<Section> previous)
    {
        if (rows.Count == 0 || sections.Count != previous.Count || list.Children.Count != rows.Count + sections.Count) return false;
        int count = 0;
        for (int i = 0; i < sections.Count; i++)
        {
            var now = sections[i];
            var old = previous[i];
            count += now.Items.Count;
            if (!now.Fallback && now.OrderKey is not (ResultOrder.Results or ResultOrder.BloomSettings)) return false;
            if (old.OrderKey != now.OrderKey || old.Fallback != now.Fallback || old.Items.Count != now.Items.Count ||
                now.Items.Count == 0 || old.Items[0].Id != now.Items[0].Id || SectionKey(old, out _) != SectionKey(now, out _)) return false;
        }
        if (count != rows.Count) return false;
        ++renderVersion;
        int at = 0;
        foreach (var section in sections)
            foreach (var item in section.Items)
                rows[at++].Reuse(item);
        Select(0, false);
        scroll.ScrollToTop();
        UpdateChrome();
        QueueRenumber();
        AnnounceResults();
        return true;
    }

    /// The slow half of a refresh: files or messages, one question at a time; the text typed meanwhile goes next.
    private async Task Slow()
    {
        slowBusy = true;
        try
        {
            await SlowOnce();
        }
        finally
        {
            slowBusy = false;
        }
        if (!slowAgain) return;
        slowAgain = false;
        await Slow();
    }

    private async Task SlowOnce()
    {
        if (!IsShowing) return;
        int v = version;
        Mode view = Mode;
        bool Current() => v == version && view == Mode && IsShowing;
        string text = box.Text;
        if (Mode == Mode.Root)
        {
            var files = await Engine.RootFiles(text, Current);
            if (files is null || !Current()) return;
            (lateFiles, lateFilesFor) = (files, text);
            InsertLate(files);
        }
        else if (Mode == Mode.Files)
        {
            work.Working = true;
            var result = await Engine.Files(text, fileKind, Current);
            if (result is null || !Current()) return;
            work.Working = false;
            sections = result;
            // the row chosen as they come, which may be another than when they were asked for
            Render(sections, keepFile ? Selected?.Id : null, keepScroll: keepFile, followKept: true);
        }
        else if (Mode == Mode.Threads && await Engine.AddMessageMatches(text, sections, Current) && Current())
            Render(sections, Selected?.Id, keepScroll: true, followKept: true);
    }

    /// A section that comes late (the files) put where 검색 결과 순서 puts it. The selection stays on the row it was on
    /// and the view where it was, moved only as far as that row needs to stay in sight when the section lands above it.
    private void InsertLate(Section s)
    {
        int at = PutLate(s);
        // A list still being built has its own schedule of rows and headings. A finished search is one flat list:
        // put just the new heading and rows in it, leaving the selection, its preview and the other rows in place.
        if (drawTo is not null || sel < 0 || s.Title is null || list.Children.Count != rows.Count + sections.Count - 1 ||
            rows.Exists(r => r.Parent != list) || sections.Sum(section => section.Items.Count) != rows.Count + s.Items.Count)
        {
            Render(sections, Selected?.Id, keepScroll: true, followKept: true);
            return;
        }
        int row = 0;
        for (int i = 0; i < at; i++) row += sections[i].Items.Count;
        int child = row == 0 ? 0 : list.Children.IndexOf(rows[row - 1]) + 1;
        list.Children.Insert(child++, Section2.Header(s.Title, s.Note));
        if (sel >= row) sel += s.Items.Count;
        foreach (var item in s.Items) list.Children.Insert(child++, AddRow(item, at: row++));
        FollowSelection(renderVersion);
        if (s.Items.Count > 0) AnnounceResults();
    }

    private int PutLate(Section s)
    {
        int at = ResultOrder.InsertAt(sections, s.OrderKey ?? ResultOrder.Files, ResultOrder.Current());
        sections.Insert(at, s);
        return at;
    }

    // Once laid out (the new rows have no size before): the selected row brought into sight.
    private void FollowSelection(int v) => Dispatcher.BeginInvoke(() =>
    {
        if (v == renderVersion && sel >= 0 && sel < rows.Count) Bring(rows[sel]);
    }, System.Windows.Threading.DispatcherPriority.Loaded);

    /// Rows built at once; a longer list gets the rest in bounded Background slices, so input can run between them
    /// (a row costs 1–2 ms: the emoji view's 88 took ~200 ms in one go). The kept row is always among the first ones.
    /// While the launcher opens, only what a screen holds comes first (ScreenRows) and the rest waits for it to be on
    /// screen (afterReveal): built first, they held the reveal back by their own time and a second layout pass. So
    /// does a list that shows from its top (each letter typed draws it anew): the rows below the fold come in slices.
    private const int FirstRows = 24;

    /// The rows the list shows at once (its height as last laid out, over a row's), one more for a part shown:
    /// the home's 명령 alone, ~20 rows below the fold, took 30 ms of the opening's first frame (measured).
    private int ScreenRows() => scroll.ActualHeight > 0 ? Math.Min(FirstRows, (int)(scroll.ActualHeight / RowHeight) + 1) : FirstRows;

    // The week picks just the rows it can draw. Several columns can fit on the first screen even
    // when the same number of rows in a single list would reach far below it.
    private static bool PickedRowsFit(Section section, HomeSheet sheet) =>
        section.PickRows is not null && sheet.Box(section.HomeKey!).Bottom <= sheet.Window.Height;

    /// A plain result's height here: lower on the home, which is looked over rather than read down.
    private double RowHeight => Mode == Mode.Root && box.Text.Length == 0 ? Row.HomeHeight : Row.ListHeight;

    private int renderVersion;
    private Search.EmptyWords? emptyWords;

    /// While rows are still to come: draws those up to the given one at once, for a key that goes to one of them.
    private Action<int>? drawTo;

    /// A search or tool list won't be used on the next opening. Stop any pending file results and row slices now,
    /// but let the chosen action run before detaching a long list. The home stays laid out and chat resumes in place.
    /// On a change to a view with no list of its own yet, detach the previous one at once.
    private void DropResults(bool now = false)
    {
        if (!now && (Mode == Mode.Chat || (Mode == Mode.Root && box.Text.Length == 0))) return;
        debounce.Stop();
        slowAgain = false;
        ++version;
        int mine = ++renderVersion;
        afterReveal = null;
        drawTo = null;
        if (now) ClearResults();
        else Dispatcher.BeginInvoke(() =>
        {
            if (mine != renderVersion || IsShowing) return;
            ClearResults();
            _ = PrepareNextHome();
        }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    private void ClearResults()
    {
        sections = [];
        emptyWords = null;
        lateFiles = null;
        lateFilesFor = null;
        sel = -1;
        inStrip = false;
        grids.Clear();
        places = null;
        homeGrid.Sheet = null;
        ClearRows();
    }

    private void ClearRows()
    {
        home = null;
        list.Children.Clear();
        cells.Children.Clear();
        homeGrid.Clear();
        rows.Clear();
        ForgetStrips();
    }

    private static List<Section> ShownSections(List<Section> secs) =>
        secs.FindAll(s => s.Renderable);

    /// `keepScroll`: the view stays where it was; `followKept` with it: then moves just enough to show the kept row.
    private void Render(List<Section> secs, string? keepId, bool keepScroll = false, bool followKept = false, bool convert = false, bool preparing = false)
    {
        turn.Live();
        bool sameHome = keepScroll && AtHome && scrollBack is null && !opening;
        if (!sameHome) ScrollGlide.End(scroll);
        drawTo = null;
        double offset = scrollBack ?? scroll.VerticalOffset;
        bool fromStrip = inStrip;
        inStrip = false;
        grids.Clear();
        int v = ++renderVersion;
        void HoldView()
        {
            // On the same home the live scroller owns its position. A notch can
            // still be queued here, or already applied by the time late rows finish.
            if (!sameHome) scroll.ScrollToVerticalOffset(offset);
            if (followKept) FollowSelection(v);
        }
        int keep = -1;
        var shown = ShownSections(secs);
        emptyWords = EmptyFor(Mode, shown);
        if (emptyWords is not null) shown.Clear();
        if (Split != SplitShown) SetColumns();
        if (Mode == Mode.Layout && (placeArea.Visibility == Visibility.Visible) != (emptyWords is null)) SetPlaces(emptyWords is null);
        if (list.VerticalAlignment != VerticalAlignment.Stretch) list.VerticalAlignment = VerticalAlignment.Stretch;
        TakeBlocks(shown);
        bool bare = shown is [{ Title: null, Widget: null, Strip: false }, ..]; // starts with a row, no header over it
        bool atHome = Mode == Mode.Root && box.Text.Length == 0;
        contentCard.Bare = atHome; // its blocks lie on plates of their own
        scroll.Background = atHome ? Theme.P.HomeFloor ?? Brushes.Transparent : Brushes.Transparent;
        list.Margin = atHome ? default
            : new Thickness(0, bare ? LauncherSpace.BareTop : LauncherSpace.ListTop, 0, LauncherSpace.ListBottom);
        bool editing = HomeEditing && atHome;
        scroll.PanningMode = atHome && !editing ? PanningMode.VerticalOnly : PanningMode.None;
        if (editing) FillDrawer();
        homeGrid.Glides = atHome && (editing || glimpse);
        var sheet = atHome && shown.TrueForAll(s => s.HomeKey is not null)
            ? new HomeSheet(shown, BodySize, convert, homeGrid.Sheet, preparing)
            : null;
        if (editing && sheet?.Follow(homeGrid.Sheet) == true) sheet = new HomeSheet(shown, BodySize, convert, preparing: preparing);
        homeGrid.Sheet = sheet;
        if (sheet is not null && !editing) RememberHomePointer();
        if (sheet is not null) Theme.P.FaintOnGlass = sheet.FaintOnGlass;
        // the home: its blocks stay as the list holds them where they would show the same (Launcher.Kept.cs)
        (string, string) look = default;
        List<(string, HomeSpot)>? keys = null;
        if (sheet is not null && (editing || shown.Count > 0))
        {
            look = HomeLook();
            keys = [];
            foreach (var s in shown) keys.Add(BlockKey(s, sheet));
        }
        if (keys is not null && (editing ? KeepEdited(shown, look, keys) : KeepHome(shown, look, keys)))
        {
            homeGrid.Whole = true;
            if (keepId is not null) keep = rows.FindIndex(r => r.Item?.Id == keepId);
        }
        else
        {
            ClearRows();
            if (editing) list.Children.Add(homeGrid); // with no block on it too: the drawer's are dropped there
            // the list as steps in order (a section's start, then its rows), so the late rows land where they belong
            var steps = new List<(Action run, bool row)>();
            Panel into = list;
            // no row kept and no view held: the list shows from its top, so the first screen is all it needs at once
            int first = opening || (keepId is null && !keepScroll) ? ScreenRows() : FirstRows, need = first, counted = 0;
            if (homeGrid.Glides) need = int.MaxValue; // the blocks set off for where they are to stand, not from a home half drawn
            var holders = new UIElement?[shown.Count];
            var starts = new int[shown.Count];
            var icons = new FavStrip?[shown.Count];
            for (int n = 0; n < shown.Count; n++)
            {
                var sec = shown[n];
                int at = n;
                // The first arrow key can start on a favorite anywhere on the page.
                if (sec.Strip) need = Math.Max(need, counted);
                // Side-by-side results occupy one line, not a separate line per key.
                // The previous view may have left a single row of height (calendar).
                if (sec.Cells && sec.Place is not null && counted <= need && need != int.MaxValue)
                    need = Math.Max(need + Math.Max(0, sec.Items.Count - 1), counted + sec.Items.Count + 1);
                if (sec.WindowPlaces) need = Math.Max(need, counted + sec.Items.Count); // side by side: a screen holds them all
                var view = sheet is null ? null : MakeBlock(sec, sheet.Spot(sec));
                int howMany = view?.Rows ?? (sec.Widget is not null || sec.Strip || sec.Grid ? 0 : sec.Items.Count);
                if (sheet is not null)
                {
                    // Each column contributes its first screen, regardless of how many rows stand in those before it.
                    var top = sheet.Box(sec.HomeKey!).Top;
                    int here = (int)Math.Ceiling((sheet.Window.Height - top) / HomeGrid.Module);
                    if (here > 0) need = Math.Max(need, counted + (PickedRowsFit(sec, sheet) ? howMany : Math.Min(here, howMany)));
                }
                steps.Add((() =>
                {
                    starts[at] = rows.Count;
                    if (view is not null)
                    {
                        var holder = PlaceBlock(sec);
                        holder.Children.Add(view);
                        holders[at] = holder;
                        icons[at] = view.Icons;
                        if (view.Icons is { } strip) strips.Add((strip, rows.Count));
                    }
                    else
                    {
                        into = StartSection(sec);
                        if (sec.Items.Count == 0 && sec.Empty is { } line) into.Children.Add(EmptyState.Line(line, RunAction));
                    }
                }, false));
                for (int i = 0; i < howMany; i++)
                {
                    var item = sec.Items[i];
                    if (keepId is not null && item.Id == keepId) need = Math.Max(need, counted + 1); // past the right column's first screen too
                    counted++;
                    var it = item;
                    steps.Add((() =>
                    {
                        if (keepId is not null && it.Id == keepId && keep < 0) keep = rows.Count;
                        var row = AddRow(it, sec.Cells && StageOn);
                        if (view is null) into.Children.Add(row);
                        else view.Add(row);
                    }, true));
                }
            }
            if (keys is not null)
                steps.Add((() =>
                {
                    // the home whole (its late rows too), one box per block: kept for the next time
                    if (homeGrid.Children.Count != shown.Count) return;
                    var blocks = new List<Block>(shown.Count);
                    for (int n = 0; n < shown.Count; n++)
                    {
                        int end = n + 1 < shown.Count ? starts[n + 1] : rows.Count;
                        blocks.Add(new Block(keys[n], shown[n].HomeKey, holders[n]!, rows.GetRange(starts[n], end - starts[n]), icons[n]));
                    }
                    home = blocks;
                    homeLook = look;
                }, false));
            int built = 0, next = 0;
            for (; next < steps.Count; next++)
            {
                if (steps[next].row && built >= need) break;
                steps[next].run();
                if (steps[next].row) built++;
            }
            homeGrid.Whole = next == steps.Count;
            if (next < steps.Count)
            {
                int from = next;
                void Rest()
                {
                    RenderSlices.Run(Dispatcher, from, steps.Count, i => { if (i == next) steps[next++].run(); }, () => v == renderVersion, // less: drawTo was there
                        () =>
                        {
                            drawTo = null;
                            homeGrid.Whole = true;
                            if (keepScroll) HoldView();
                        });
                }
                drawTo = row =>
                {
                    int had = rows.Count;
                    while (rows.Count <= row && next < steps.Count) steps[next++].run();
                    homeGrid.Whole = next == steps.Count;
                    if (rows.Count > had) UpdateLayout(); // the row gone to is brought into sight by its size
                };
                if (opening) afterReveal = Rest;
                else Dispatcher.BeginInvoke(Rest, System.Windows.Threading.DispatcherPriority.Background);
            }
            if (rows.Count == 0 && strips.Count == 0 && grids.Count == 0)
            {
                ShowPreview(null);
                if (emptyWords is null) ShowStage(null);
                if (shown.Count == 0 && !editing)
                    SayNothing(emptyWords ?? new Search.EmptyWords(G.Search, atHome ? Tr("검색어를 입력하세요", "Type to search") : Tr("검색 결과 없음", "No results found")));
            }
        }
        sel = -1;
        TakeNames(); // until OpenGrids has groups to name
        var keepIcon = FindIcon(keepId);
        if (grids.Count > 0) keep = OpenGrids(shown, keepId) ? 0 : -1;
        else if (EditsHome || sheet is not null && keepId is null) strip?.Select(-1);
        // An item in both a strip and a block stays chosen in the one it was chosen in.
        else if (strips.Count > 0 && (keep < 0 || (fromStrip && keepIcon is not null)))
        {
            var (icons, cell) = keepIcon ?? FirstIcon();
            SelectIcon(icons, cell, false);
        }
        // On an empty day Enter must not postpone the next day's first reminder. Tab can still reach it.
        else if (keep >= 0 || Mode != Mode.Calendar || shown is not [{ Empty: not null }, ..]) Select(Math.Max(0, keep), false);
        if (keepScroll) HoldView();
        else if (keep < 0 && keepIcon is null) scroll.ScrollToTop(); // a kept favorite, as a kept row, keeps the view on it
        UpdateChrome();
        QueueRenumber(); // a home kept in place reorders `rows` without adding any
        if (!atHome) AnnounceResults();
        else refitRailBoxes?.Invoke();
    }

    /// Reused rows and files inserted later change the answer without drawing the whole list again.
    private void AnnounceResults()
    {
        if (!box.IsKeyboardFocused || grids.Count != 0 || !Announcements.Listening) return;
        int n = rows.Count;
        string first = Selected?.Title ?? emptyWords?.Title ?? Tr("검색 결과 없음", "No results found");
        Announcements.Say(box, n > 1 ? Tr($"{n}개, {first}", $"{n} results, {first}") : first, "results");
    }

    /// In file search, other places to look become buttons after the view's own steps. The root keeps its rows.
    internal static Search.EmptyWords? EmptyFor(Mode mode, List<Section> shown)
    {
        if (mode == Mode.Calendar || shown is not [{ Empty: { } words, Items.Count: 0 }, ..]) return null;
        if (shown.Count == 1) return words;
        if (mode != Mode.Files || shown is not [_, { Fallback: true } other]) return null;
        var steps = new List<ActionItem>(words.Steps);
        foreach (var item in other.Items.OrderBy(i => i.Kind == ItemKind.Ai))
            if (item.Run is { } run)
                steps.Add(new ActionItem { Title = item.Title, Keys = item.AccessoryKeys, StayOpen = item.StayOpen, Run = run });
        return words with { Steps = [.. steps] };
    }

    private void SayNothing(Search.EmptyWords words)
    {
        list.VerticalAlignment = VerticalAlignment.Center;
        list.Margin = new Thickness(LauncherSpace.Side, 0, LauncherSpace.Side, 32);
        list.Children.Add(new EmptyState(words, step =>
        {
            if (!FilesOnTheirWay) RunAction(step);
        }));
    }

    private HomeBlockView MakeBlock(Section s, HomeSpot at)
    {
        Action? fold = s.Collapsed ? () => FoldBlock(s.HomeKey!, false) : null;
        return new HomeBlockView(s, at, fold);
    }

    /// The box of a block among those of the home, with nothing in it yet.
    private Grid PlaceBlock(Section s, int at = -1)
    {
        var holder = new Grid { Tag = s.HomeKey };
        homeGrid.Regain(s.HomeKey!);
        HomeColumns.SetApart(holder, s.HomeApart);
        if (homeGrid.Parent is null) list.Children.Add(homeGrid);
        homeGrid.Children.Insert(at >= 0 ? at : homeGrid.Children.Count, holder); // the keyboard order follows in IndexHome
        return holder;
    }

    /// A section in an ordinary list of results, with its own header or its own layout.
    private Panel StartSection(Section s)
    {
        if (s.Cells && StageOn) return StartCells();
        if (s.Place is { } place) return place(list);
        if (s.WindowPlaces) return StartPlaces(s);
        if (s.Title is not null && !s.Strip)
            list.Children.Add(Section2.Header(s.Title, s.Note, s.Widget is not null ? s.Reload : null, open: s.Open, extra: s.Choice?.Invoke()));
        if (s.Rows is { } lay)
        {
            var own = lay();
            list.Children.Add(own);
            return own;
        }
        if (s.Grid) list.Children.Add(AddGrid(s));
        if (s.Widget is { } make) list.Children.Add(make());
        else if (s.Strip)
        {
            var st = MakeStrip(s);
            strips.Add((st, rows.Count));
            list.Children.Add(st);
        }
        return list;
    }

    /// One result row, wired to select and run; added to `rows` (the keyboard's order). `cell`: a value cell under the stage.
    private Row AddRow(ResultItem item, bool cell = false, int at = -1)
    {
        Row r = cell ? Row.Cell(item, StageSmall) : item.Data is Func<ResultItem, Row> own ? own(item)
            : item.Data is LabHomeBlocks.Start ? StartButton.Of(item) : item.Data is LabHomeBlocks.Drop drop ? LabDropRow(item, drop) : item.Kind == ItemKind.Calc && !ResultsBeside ? Row.Calc(item)
            : View(Mode).TwoLines ? item.Kind is ItemKind.Ai or ItemKind.WebSearch ? Row.Result(item, Row.UnderTwoLinesHeight, Icons.TwoLineTile) : Row.TwoLines(item) : View(Mode).Split || Mode == Mode.Calendar ? Row.Compact(item, Mode == Mode.Calendar)
            : Row.Result(item, RowHeight);
        r.PointToSelect = PicksHome;
        r.Clicked = () =>
        {
            Select(rows.IndexOf(r), false);
            RunSelected(null);
        };
        r.RightClicked = () =>
        {
            Select(rows.IndexOf(r), false);
            OpenActions();
        };
        r.SideClicked = act =>
        {
            if (FilesOnTheirWay) return;
            Select(rows.IndexOf(r), false);
            RunAction(act);
        };
        if (item.MoveTo is not null) RowReorder.Attach(r, RefreshTo);
        else if (RowDrag.Offered(item) != 0) RowDragOut.Attach(r, DragEnded);
        FitRow(r);
        if (at < 0) rows.Add(r);
        else rows.Insert(at, r);
        QueueRenumber();
        return r;
    }

    private void Select(int index, bool bring = true)
    {
        if (rows.Count == 0)
        {
            sel = -1;
            return;
        }
        index = Math.Clamp(index, 0, rows.Count - 1);
        if (inStrip)
        {
            inStrip = false;
            strip?.Select(-1);
        }
        if (sel >= 0 && sel < rows.Count) rows[sel].Selected = false;
        sel = index;
        rows[sel].Selected = true;
        if (bring)
        {
            Bring(rows[sel]);
            if (rows[sel].Item is { } item) Announcements.Say(box, item.Title, "results");
        }
        if (Split) ShowPreview(rows[sel].Item);
        else ShowStage(rows[sel].Item);
        UpdateChrome();
    }

    /// A row scrolled into sight with a little of what is above and below it.
    private static void Bring(Row r) => r.BringIntoView(new Rect(0, -30, r.ActualWidth, r.ActualHeight + 60));

    /// Ctrl+1…9: the favorite in that place of the row as shown (ones that can't show — a removed app, a feature switched
    /// off — take no number), from any view of the root.
    private void RunFavorite(int i)
    {
        var shown = strips.Find(s => s.Icons.FirstFavorite >= 0).Icons;
        var item = shown is not null && Mode == Mode.Root && box.Text.Length == 0 ? shown.FavoriteAt(i)
            : Favorites.Current.Items.Select(Engine.FromFavorite).OfType<ResultItem>().ElementAtOrDefault(i);
        if (item?.Run is not { } run) return;
        if (!item.StayOpen) Dismiss();
        try
        {
            run();
        }
        catch (Exception e)
        {
            Log.Error("favorite " + item.Id, e);
        }
    }

    private void Move(int delta)
    {
        if (StartHomeSelection()) return;
        if (inStrip && delta is 1 or -1 && strip!.NextLine(stripSel, delta) is >= 0 and var cell)
        {
            SelectStrip(cell);
            return;
        }
        drawTo?.Invoke(delta == -1 && sel <= 0 ? int.MaxValue : sel + delta); // ↑ from the first row goes to the last one
        if (NextStop(sel, inStrip ? stripOn : -1, delta, rows.Count, strips.ConvertAll(s => s.At)) is not { } to) return;
        if (to < 0) SelectIcon(strips[~to].Icons, strips[~to].Icons.Last); // the icon it was left on
        else Select(to);
    }

    public void RunSelected(string? combo)
    {
        var item = Selected;
        if (item is null)
        {
            if (combo is null && !FilesOnTheirWay && emptyWords?.Steps is [var first, ..]) RunAction(first);
            return;
        }
        if (combo is not null)
        {
            var act = ActionsFor(item).FirstOrDefault(a => a.Keys == combo);
            if (act is not null) RunAction(act);
            return;
        }
        if (item.Run is null) return;
        if (Mode == Mode.Root && box.Text.Trim().Length > 0) QueryMemory.Learn(box.Text, item.Id);
        if (!item.StayOpen) Dismiss();
        try
        {
            item.Run();
        }
        catch (Exception e)
        {
            Log.Error("run " + item.Id, e);
        }
    }
}
