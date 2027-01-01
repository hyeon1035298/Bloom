using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Ai;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// Settings by category (in SettingsWindow): the categories in `Nav` on the left, the open one's name and parts in `Head`
/// over the page, and here the page itself, grouped cards that scroll under the head.
/// ↑↓ move, Enter switches, ←→ for choices, Ctrl+Tab / Ctrl+PgDn for the next category.
/// A filter shows the matching lines of every category, headed by their category.
internal sealed partial class SettingsView : ScrollViewer
{
    private readonly Host host;
    private readonly PageTurn turn = new();
    private readonly StackPanel stack = new();
    public readonly SettingsNav Nav = new();
    public readonly PageHead Head = new();
    public readonly Border Category = new() { Margin = new Thickness(12, 0, 0, 0), MaxWidth = 192, Visibility = Visibility.Collapsed };
    private bool compact;
    private readonly List<Action<bool>> densityChanges = [];
    private readonly List<(Row row, Action? toggle, Func<int, bool>? step, string group, string title)> rows = new();
    private readonly List<Dropdown> dropdowns = new();
    /// The categories; `parent` names the one a sub-page sits under (an add-on's under 애드온), `mark` its dot in the list.
    private readonly List<(string key, string title, char glyph, string section, string? parent, System.Windows.Media.Brush? mark)> pages = new();
    private readonly Dictionary<string, int> hits = new();
    /// The open page's groups by title, with the title as drawn: the parts its head goes to (SettingsView.Head).
    private readonly List<(string title, FrameworkElement head)> heads = new();
    private readonly Dictionary<Row, (OrderedRows list, string key)> orderKeys = new(); // the lines of an ordered list (Ctrl+↑↓ moves one)
    private int sel;
    /// `sel` is chosen: a page opens with nothing chosen, until an arrow, a click, the keyboard moving into a line or a way
    /// to a line (ScrollGroup, GoFeature) chooses one; what the filter found has its first line chosen at once.
    private bool shown;
    private static string? drawing; // "AI로 전부 그리기" while it runs
    private string lastFilter = "";
    private string? drawnPage;
    private string? navPage; // the category last marked in Nav
    private bool redrawOwed; // something outside moved while a field was typed in or the mouse held (Follow)
    private bool rebuildQueued; // RebuildSoon's build is on its way
    private readonly EdgeFade? fade; // the lines melt away at the head and at the foot
    private List<Ai.McpServerDef>? mcpFound; // 설정 > PC 작업 · MCP: the servers found on this PC, read once a visit
    private System.Threading.Tasks.Task<List<Ai.McpServerDef>>? mcpReading; // the read of mcpFound under way (ReadMcp)
    /// Where a page found a program on the PC (a CLI, a player), by what it asked for (Found): looked up once while the
    /// window stays in front, again when it comes back (Redraw), so one installed meanwhile shows.
    private readonly Dictionary<(string, string?), Task<string?>> programs = new();
    private readonly HashSet<Task<string?>> waitingForPrograms = [];
    private IReadOnlyList<Native.MonitorNames.Screen>? screensNow; // the monitors, read once a build (Screens)

    /// Collect mode (SettingsCatalog): the lines the pages add are recorded here as text instead of built as rows.
    private List<SettingsCatalog.Line>? collected;
    private string? collectPage; // … of this page alone; null: of every page

    /// The open category; kept for the next time the window opens.
    private static string current = "general";
    private string before = "general"; // the one open before OpenOn's

    // where Build is: the sidebar section, the category and group the next lines go into
    private string section = "", pageKey = "", pageTitle = "", groupTitle = "";
    private StackPanel? card;

    /// Clears the window's filter line (a category picked while filtering).
    public Action? ClearFilter;

    /// Puts the keyboard back in the window's filter line (after a number field is done).
    public Action? FocusFilter;

    /// The empty search page has its own key hints instead of the footer's.
    public Action<bool>? ShowKeyHints;

    public SettingsView(Host host) : this(host, collectOnly: false)
    {
    }

    /// `collectOnly`: for Collect alone (SettingsCatalog), never shown: no scroll template, nothing followed.
    internal SettingsView(Host host, bool collectOnly)
    {
        this.host = host;
        if (collectOnly) return;
        KeyboardNavigation.SetTabNavigation(Nav, KeyboardNavigationMode.Once);
        KeyboardNavigation.SetDirectionalNavigation(Nav, KeyboardNavigationMode.Contained);
        Content = stack;
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Focusable = false;
        Template = Launcher.ThinScroll();
        fade = new EdgeFade(this);
        FollowHead();
        // a field left, or a slider or the scroll bar let go: what moved meanwhile shows now
        LostKeyboardFocus += (_, _) => PayRedraw();
        LostMouseCapture += (_, _) => PayRedraw();
        // 업데이트 확인's line and the AI accounts' sign-in lines follow while the window is open
        Loaded += (_, _) =>
        {
            Updates.Changed += OnUpdates;
            UsageLogin.Changed += OnUpdates;
            GptCatalog.Updated += OnCatalog;
            ClaudeCatalog.Updated += OnCatalog;
            ApiCatalog.Updated += OnCatalog;
            OmpCatalog.Updated += OnCatalog;
            Addons.AddonHub.Changed += OnAddons;
            EmbeddedEverything.Changed += OnEverything;
            Motion.Changed += OnWindowsEffects;
            host.Setup.Changed += OnSetup;
            _ = host.Setup.DetectAsync();
        };
        Unloaded += (_, _) =>
        {
            Updates.Changed -= OnUpdates;
            UsageLogin.Changed -= OnUpdates;
            GptCatalog.Updated -= OnCatalog;
            ClaudeCatalog.Updated -= OnCatalog;
            ApiCatalog.Updated -= OnCatalog;
            OmpCatalog.Updated -= OnCatalog;
            Addons.AddonHub.Changed -= OnAddons;
            addonStatuses.Invalidate(clear: true);
            ForgetPrograms();
            EmbeddedEverything.Changed -= OnEverything;
            Motion.Changed -= OnWindowsEffects;
            host.Setup.Changed -= OnSetup;
            foreach (var dd in dropdowns) dd.Close();
            LeaveHome();
        };
    }

    private void OnUpdates() => Follow(() => true, false);

    /// A model list came in: the pages that offer its models.
    private void OnCatalog() => Follow(() => current is "ai" or "accounts" || lastFilter.Length > 0, false);

    /// AI chat uses another AI or account: the pages that say which.
    internal void ChatMoved() => Follow(() => current is "ai" or "accounts" || lastFilter.Length > 0, true);

    /// An add-on's status moved (the host started, the symbol files came in, the taskbar's folders changed): its page
    /// follows where it is scrolled to.
    private void OnAddons() => Follow(() =>
    {
        addonStatuses.Invalidate();
        return OnAddonPages || current == "notices" || lastFilter.Length > 0;
    }, true);

    /// The window came back to the front: whatever moved meanwhile, where the page is scrolled to, held back like the
    /// rest under a field being typed in; the programs found are looked for again.
    internal void Redraw()
    {
        addonStatuses.Invalidate();
        ForgetPrograms();
        _ = host.Setup.DetectAsync();
        Follow(() => true, true);
    }

    internal void ForgetPrograms()
    {
        programs.Clear();
        waitingForPrograms.Clear();
    }

    /// Capture the setting with its key. Rebuild only if the current page still needs this very lookup.
    internal (bool Ready, string? Path) Found(string kind, string? setting, Func<string?, string?> find)
    {
        if (collected is not null) return (true, null);
        var key = (kind, setting);
        if (!programs.TryGetValue(key, out var read))
        {
            programs[key] = read = Task.Run(() =>
            {
                try { return find(setting); }
                catch (Exception e)
                {
                    Log.Write($"program discovery: {kind} {e.GetType().Name}");
                    return null;
                }
            });
            _ = read.ContinueWith(done => Follow(() => waitingForPrograms.Contains(done), true), TaskScheduler.Default);
        }
        if (read.IsCompletedSuccessfully) return (true, read.Result);
        waitingForPrograms.Add(read);
        return (false, null);
    }

    /// The monitors connected now, read once a build however many lines show them.
    private IReadOnlyList<Native.MonitorNames.Screen> Screens() => screensNow ??= Native.MonitorNames.Read();

    /// Several hosts can answer before the dispatcher gets a turn. Check every answer against the current page,
    /// but build and lay out that page only once. The senders never wait for a build under the lock.
    private readonly List<(Func<bool> Shows, bool InPlace)> updates = [];

    /// Something outside moved what a page shows: the page follows while `shows` (built again where it is scrolled to
    /// when `inPlace`), but not under a field being typed in or the mouse held (the redraw would drop the text or the
    /// drag); then it is owed, and comes once they are let go (PayRedraw).
    private void Follow(Func<bool> shows, bool inPlace)
    {
        if (Dispatcher.HasShutdownStarted) return;
        lock (updates)
        {
            updates.Add((shows, inPlace));
            if (updates.Count > 1) return;
        }
        Dispatcher.BeginInvoke(() =>
        {
            (Func<bool> Shows, bool InPlace)[] batch;
            lock (updates)
            {
                batch = updates.ToArray();
                updates.Clear();
            }
            if (!IsLoaded || !IsVisible) return;
            bool due = false, keep = false;
            foreach (var update in batch)
            {
                if (!update.Shows()) continue;
                due = true;
                keep |= update.InPlace;
            }
            if (!due) return;
            if (InUse())
            {
                redrawOwed = true;
                return;
            }
            if (keep) RebuildInPlace();
            else Build(lastFilter);
        }, System.Windows.Threading.DispatcherPriority.Background);
    }

    /// A field left or the mouse let go: the redraw held back meanwhile, where the page is scrolled to.
    private void PayRedraw()
    {
        if (!redrawOwed) return;
        redrawOwed = false;
        Follow(() => true, true);
    }

    /// A field on the page has the keyboard (or kept it as the window's focus while another window is in front, so
    /// the text typed so far comes back with the window), or the mouse is held on the page (a slider, the scroll bar).
    private bool InUse()
    {
        foreach (var focused in new[] { Keyboard.FocusedElement, FocusManager.GetFocusedElement(FocusManager.GetFocusScope(this)) })
            if (focused is DependencyObject field && field is TextBox or KeyRecorder { IsListening: true } && IsAncestorOf(field)) return true;
        return Mouse.Captured is DependencyObject held && (held == this || IsAncestorOf(held));
    }

    /// A system theme or connection change may arrive during composition. Keep the field until it is left.
    internal void Repaint(string filter)
    {
        if (InUse()) redrawOwed = true;
        else Build(filter);
    }

    /// Builds again once the handlers running now are done (a value other lines follow); asks before then make one build.
    private void RebuildSoon()
    {
        if (rebuildQueued) return;
        rebuildQueued = true;
        Dispatcher.BeginInvoke(() =>
        {
            rebuildQueued = false;
            Build(lastFilter);
        });
    }

    /// Builds again where the page is scrolled to (a fold, a folder picked, an add-on's state changing).
    private void RebuildInPlace()
    {
        double y = VerticalOffset;
        Build(lastFilter);
        ScrollToVerticalOffset(y);
    }

    // ── a page's measures ──
    /// The heading and every section share one measure. The extra end room keeps the scroll thumb off the content.
    private const double BodyWidth = 696, DirectoryWidth = 824;
    private const double Side = 0, CardPad = 0, LineGap = 0, WordPad = 16, EndPad = 12;

    /// A line's height with its name alone and with words under it, here and in a small window.
    private const double PlainHeight = 46, DescribedHeight = 60, CompactPlain = 42, CompactDescribed = 51;

    public void Compact(bool value)
    {
        compact = value;
        if (!value && Category.Child is Dropdown picker) picker.Close();
        Head.Compact(value);
        PageRoom();
        foreach (var line in rows) Density(line.row);
        foreach (var update in densityChanges) update(compact);
    }

    // A change of density updates the controls in place, including a live picker or a field being edited.
    private void OnDensity(Action<bool> update)
    {
        densityChanges.Add(update);
        update(compact);
    }

    private void PageRoom()
    {
        bool directory = current == "addons" && lastFilter.Length == 0;
        Head.Visibility = compact && directory ? Visibility.Collapsed : Visibility.Visible;
        Head.MaxWidth = stack.MaxWidth = directory ? DirectoryWidth : BodyWidth;
        double start = compact ? 13 : 32, end = compact ? 13 : 48;
        Head.Margin = new Thickness(start, compact ? 6 : directory ? 1 : 6, end, 0);
        stack.Margin = new Thickness(start, 0, end, compact ? 16 : 32);
    }

    private void Density(Row row)
    {
        if (row.MinHeight is PlainHeight or CompactPlain) row.MinHeight = compact ? CompactPlain : PlainHeight;
        else if (row.MinHeight is DescribedHeight or CompactDescribed) row.MinHeight = compact ? CompactDescribed : DescribedHeight;
    }

    /// Keep the inset of a centred, single-line description when a second line
    /// grows the row beyond its minimum height. Blank supplies the outer 3 dip.
    private const double WordsEnds = 8, AboutGap = 2;

    /// The room over a page's first group, over the next ones, over a second card of one group, and under a group's title.
    private double FirstGap => compact ? 12 : 36;
    private double GroupGap => compact ? 20 : 36;
    private const double TitleGap = 10, CardGap = 8, HeadHeight = 22;

    /// A group's title in from its card's edge.
    private const double TitleInset = 0;

    /// The words' size: a line's title, what is said about it and how high a line of that is, a group's title and the line
    /// of a fold, a small mark after a title.
    private const double TitleSize = 13, AboutSize = TextSize.Aside, AboutTall = 18, GroupSize = 14, MarkSize = 12;

    /// How much of an off feature's control shows (Still).
    private const double StillOpacity = 0.5;

    /// A line of a card with nothing on it yet, `height` at the least (none: a plain line's).
    private static Row Blank(double? height = null)
    {
        var r = new Row(null, double.NaN)
        {
            MinHeight = height ?? PlainHeight,
            CornerRadius = Radii.Row,
            Margin = new Thickness(0, LineGap, 0, LineGap),
            Padding = new Thickness(0, 3, EndPad, 3),
            Selectable = false,
        };
        r.Cells.ColumnDefinitions[0].Width = new GridLength(WordPad);
        return r;
    }

    /// The words of a line: `title` over what is said about it, normally two lines at most; Korean words are kept whole.
    private static StackPanel Words(UIElement title, string? sub)
    {
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, WordsEnds, 0, WordsEnds), Children = { title } };
        if (sub is not { Length: > 0 }) return words;
        var about = Theme.T(Hangul.KeepAll(sub), AboutSize, Theme.P.TextFaint, Theme.Medium);
        about.TextWrapping = TextWrapping.Wrap;
        about.LineHeight = AboutTall;
        about.MaxHeight = 2 * AboutTall + 1; // a line is as high as whole pixels make it
        about.Margin = new Thickness(0, AboutGap, 0, 0);
        words.Children.Add(about);
        return words;
    }

    /// A line: its title over a faint word about it, its control at the end, and no icon (the sidebar carries the page's).
    /// `folded`: a match from under a 자세히 fold, marked so after its title. `below`: a row of keys under the title and its line, inside the line, so its highlight takes them in too.
    /// `lead`: a small picture before the title (what a switch turns on, AddonPictures.Tile). `picked`: what is picked now,
    /// after the title in quieter words ("자리, 오른쪽 아래").
    private static Row Line(string title, string? sub, FrameworkElement? control, bool folded = false, FrameworkElement? below = null, FrameworkElement? lead = null,
        string? picked = null)
    {
        var r = Blank(sub is { Length: > 0 } ? DescribedHeight : null);
        if (lead is not null)
        {
            lead.Margin = new Thickness(0, 0, 14, 0);
            r.Add(lead, GridLength.Auto);
        }
        FrameworkElement Title()
        {
            var t = Theme.T(picked is null ? title : title + ", ", TitleSize, Theme.P.Text, Theme.Semi);
            if (!folded && picked is null) return t;
            var line = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            line.Children.Add(t);
            if (picked is not null) line.Children.Add(Theme.T(picked, TitleSize, Theme.P.TextDim));
            if (!folded) return line;
            var more = Theme.T(Tr("자세히", "Details"), MarkSize, Theme.P.TextFaint);
            more.Margin = new Thickness(8, 1, 0, 0);
            more.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(more);
            return line;
        }
        FrameworkElement words = Words(Title(), sub);
        if (below is not null)
        {
            var both = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            both.Children.Add(words);
            both.Children.Add(below);
            words = both;
        }
        r.Add(words, new GridLength(1, GridUnitType.Star));
        if (control is not null)
        {
            if (control is Dropdown list) list.Named = title;
            if (control is Switch sw) sw.Bind(title, () => r.Clicked?.Invoke());
            control.Margin = EndRoom;
            r.Add(control, GridLength.Auto);
            Yield(r, words, control, sub is { Length: > 0 } ? WordsLeast : Math.Min(WordsLeast, TextWidth.Of(title, TitleSize, Theme.Regular)));
        }
        return r;
    }

    /// A line's words keep at least this much of its width: a wide control goes under them where they would have less.
    private const double WordsLeast = 160;

    private static readonly Thickness EndRoom = new(16, 0, 0, 0), UnderRoom = new(0, 6, 0, 6);

    private static void Yield(Row r, FrameworkElement words, FrameworkElement control, double least)
    {
        int at = Grid.GetColumn(words), end = Grid.GetColumn(control);
        bool under = false;
        r.SizeChanged += (_, e) =>
        {
            if (!e.WidthChanged) return;
            double wide = control.DesiredSize.Width - control.Margin.Left + EndRoom.Left; // its margin is in it
            double room = under ? words.ActualWidth : words.ActualWidth + control.DesiredSize.Width;
            if (room - wide < least == under) return;
            under = !under;
            r.Cells.RowDefinitions.Clear();
            if (under)
                for (int i = 0; i < 2; i++) r.Cells.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(control, under ? 1 : 0);
            Grid.SetColumn(control, under ? at : end);
            control.HorizontalAlignment = under ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
            control.Margin = under ? UnderRoom : EndRoom;
        };
    }

    /// A category: its name over its page (PageHead), an entry in the list on the left. A sub-page (`parent`) has the way
    /// back before its name, and sits indented under its parent in the list.
    /// False: none of its lines show (another category is open, no filter, not collecting), so the caller adds none.
    private bool Page(string key, string title, char glyph, string filter, string? parent = null, System.Windows.Media.Brush? mark = null)
    {
        pages.Add((key, title, glyph, section, parent, mark));
        pageKey = key;
        pageTitle = title;
        needs = null;
        Header("");
        groupShown = false;
        return collected is not null ? collectPage is null || key == collectPage : filter.Length > 0 || key == current;
    }

    private bool groupShown; // the page has a group on it already (the first sits closer to the page's head)
    private bool groupHeaded; // the group's title is drawn (GroupHead)
    private double cardTop; // the room over the group's next card, or over its tiles
    private string? groupNote; // a word beside the group's title
    private string? groupTip; // more about it, with the pointer on the title
    private string? groupDrawn; // the title as drawn, where it names the first thing under it rather than the group
    private (string text, Action click)? groupButton; // a text button at the end of the group's title
    private bool groupOwn; // the group's first line is its title (Header)

    /// A group of lines inside the category: a small title over one card; `note` a word about it beside or under the
    /// title, `tip` more about it with the pointer on the title, `button` a text button at its end (미리 보기, 목록 다시
    /// 읽기), `drawn` what the title reads on the page instead of the group's name. `own`: its first line is the switch of
    /// all the others, named as the group is, and is the title itself, on the card; not where a note or a button needs a
    /// title to stand beside.
    private void Header(string title, string? note = null, (string text, Action click)? button = null, string? drawn = null, bool own = false, string? tip = null)
    {
        groupTitle = title;
        groupNote = note;
        groupTip = tip;
        groupButton = needs is null ? button : null;
        groupDrawn = drawn;
        groupOwn = own && note is null && button is null;
        groupHeaded = false;
        card = null;
        dimming = false;
    }

    /// The open page's group's title, drawn once, with the group's first line.
    private void GroupHead()
    {
        if (groupHeaded) return;
        groupHeaded = true;
        bool first = !groupShown;
        cardTop = first ? FirstGap : GroupGap;
        groupShown = true;
        if (groupTitle.Length == 0 || groupOwn) return;
        var title = Theme.T(groupDrawn ?? groupTitle, GroupSize, Theme.P.Text, Theme.Semi);
        title.ToolTip = groupTip;
        var head = HeadLine(title, groupNote, groupButton, cardTop);
        bool repeated = first && groupNote is null && groupButton is null && current is "theme" or "addons";
        OnDensity(small =>
        {
            bool named = !(small && repeated); // the page's head right above says the same; its room stays over the card
            title.Visibility = named ? Visibility.Visible : Visibility.Collapsed;
            head.MinHeight = named ? HeadHeight : 0;
            head.Margin = new Thickness(Side + TitleInset, first ? FirstGap : GroupGap, Side, named ? TitleGap : 0);
        });
        cardTop = 0;
        stack.Children.Add(head);
        heads.Add((groupTitle, head));
    }

    /// A title over a card, `top` under what is above it: a word about it beside or under it, a text button at its end.
    private static DockPanel HeadLine(FrameworkElement title, string? note, (string text, Action click)? button, double top)
    {
        var head = new DockPanel { MinHeight = HeadHeight, Margin = new Thickness(Side + TitleInset, top, Side, TitleGap) };
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level2);
        if (button is { } press)
        {
            var b = ToolUi.TextButton(press.text, press.click);
            b.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(b, Dock.Right);
            head.Children.Add(b);
        }
        if (note is { Length: > 0 })
        {
            var words = Theme.T(Hangul.KeepAll(note), 13, Theme.P.TextOnFrame, ellipsis: false);
            words.TextWrapping = TextWrapping.Wrap;
            words.LineHeight = 20;
            words.Margin = new Thickness(0, 2, 0, 0);
            head.Children.Add(new StackPanel { Children = { title, words } });
        }
        else head.Children.Add(title);
        return head;
    }

    /// The card the next line goes into (made on the first line, so empty groups leave nothing).
    private StackPanel Card()
    {
        if (card is not null) return card;
        GroupHead();
        card = new StackPanel();
        var plate = CardOf(card, new Thickness(Side, cardTop, Side, 0));
        if (cardTop == CardGap)
            OnDensity(small => plate.Margin = new Thickness(Side, small ? 4 : CardGap, Side, 0));
        stack.Children.Add(plate);
        if (groupOwn) heads.Add((groupTitle, plate)); // what goes to the title goes to the card
        return card;
    }

    /// Continue the same named section on a new surface. Search and shortcuts still see one group.
    private void NextCard()
    {
        card = null;
        cardTop = CardGap;
    }

    /// The name of `r` as the title of its card.
    private static void AsTitle(Row r)
    {
        foreach (var words in r.Cells.Children.OfType<StackPanel>())
            if (words.Children is [TextBlock name, ..])
            {
                name.FontWeight = Theme.Semi;
                return;
            }
    }

    /// The outer stroke does not take room from the first or last line.
    private static SmoothBorder CardOf(StackPanel lines, Thickness margin = default) => new()
    {
        Background = Theme.P.Card,
        OuterLine = Theme.P.Line,
        CornerRadius = Radii.Card,
        Padding = new Thickness(CardPad),
        Margin = margin,
        Child = lines,
    };

    /// A line (when it shows: the open category, or a match while filtering) → its row, else null.
    /// A line with an action but no control of its own (계정 추가…, 둘러보기, 업데이트 기록) ends in a › and takes the hand
    /// cursor, as an add-on's line does, so it reads as something to press and not as a fact.
    private Row? Add(string title, LineWords sub, FrameworkElement? control, Action? toggle, Func<int, bool>? step, string filter)
    {
        bool action = control is null && toggle is not null;
        return Place(title, sub, () =>
        {
            if (action)
            {
                control = Theme.Glyph(G.Right, 10, Theme.P.TextFaint);
                control.VerticalAlignment = VerticalAlignment.Center;
            }
            var row = Line(title, sub.Shown, control, folding && filter.Length > 0);
            if (action) row.Cursor = Cursors.Hand;
            return row;
        }, toggle, step, filter);
    }

    // ── 자세히 · N개 ──
    /// The folds open now (page/fold), kept while this window is open; a new window starts with all of them folded.
    private readonly HashSet<string> unfolded = new();
    private bool folding; // the lines being added are a fold's
    private bool indenting; // the lines being added belong to the line above them (shown while it is on): set in by 20
    private string? nextTip; // a tooltip for the next line (Tip)
    private string? nextAlso; // more words the next line is found by, which its tooltip has
    private readonly List<string> nextNames = new(); // the values of the next line, found from their own beginning (Named)

    /// The defaults a fold compares the values with (바꾼 값 N개).
    private static readonly Settings Defaults = new();

    /// A tooltip on the next line placed (its numbers, what the line under it leaves out).
    private void Tip(string text) => nextTip = text;

    /// Names the next line is found by, each on its own: the values it offers. Read only while there is something to find.
    private void Named(IEnumerable<string> names)
    {
        if (collected is not null || lastFilter.Length > 0) nextNames.AddRange(names);
    }

    /// The next line is placed or passed over: what was kept for it is spent.
    private void Spend()
    {
        (nextTip, nextAlso) = (null, null);
        nextNames.Clear();
    }

    /// Words worth knowing once: with the pointer on the line, and `shown` of them under its name.
    private static LineWords Hover(string? words, string? shown = null) => words is { Length: > 0 } ? new LineWords(shown, words, words) : shown;

    /// Words the name has said already: only the searches read them.
    private static LineWords Unsaid(string words) => new(null, null, words);

    private static string? Together(string? first, string? then) => first is null ? then : then is null ? first : first + "\n" + then;

    /// 자세히 · N개: the rarely changed lines of a card, folded under a last line that opens and closes them; folded, it
    /// counts the ones whose value is not the default. Filtering and collecting ignore the fold (every line is found, and
    /// a match is marked 자세히). `lines`: whether the value is changed, and what adds the line.
    private void More(string id, string filter, List<(bool changed, Action add)> lines)
    {
        if (lines.Count == 0) return;
        int changed = lines.Count(l => l.changed);
        if (!Opens(id, Tr($"자세히, {lines.Count}개", $"More, {lines.Count}"), filter, out _, changed > 0 ? Tr($"바꾼 값 {changed}개", $"{changed} modified") : null)) return;
        folding = true;
        foreach (var (_, add) in lines) add();
        folding = false;
    }

    /// Whether the lines of a fold are to be laid out: its line stands over them (`line`, with `note` after its name while it
    /// is shut), and a search looks through them as if there were no fold.
    private bool Opens(string id, string title, string filter, out Row? line, string? note = null)
    {
        line = null;
        if (Searched(filter)) return true;
        string key = pageKey + "/" + id;
        bool open = unfolded.Contains(key);
        line = Disclose(title, open ? null : note, open, () =>
        {
            if (!unfolded.Remove(key)) unfolded.Add(key);
            RebuildInPlace();
        }, filter);
        return open;
    }

    /// `lines` of a feature. Switched off on 기능 it takes them with it: one line in their place says so, and Enter opens
    /// 기능; each of them is still found (Behind).
    private void OfFeature(string key, string filter, Action lines)
    {
        if (Features.On(key)) lines();
        else if (collected is null && filter.Length == 0) Add(Features.All.First(f => f.key == key).name, FeatureOff, null, () => Go("features"), null, filter);
        else Behind(FeatureOff, () => Go("features"), filter, lines);
    }

    /// What a line of a feature that is switched off says.
    internal static string FeatureOff => Tr("꺼진 기능, 기능에서 켜기", "Feature off, enable in Features");

    /// The lines after a feature's switch (FeatureGate) while it is off, until the group or the page ends (Header, Page)
    /// or EndGate.
    private bool dimming;

    /// An off feature's line (FeatureGate), shown for what it holds: its words faint, whatever else is on it fainter, and it
    /// takes no click.
    private static void Still(Row r)
    {
        r.IsEnabled = false;
        Quiet(r.Cells);

        static void Quiet(UIElement part)
        {
            if (part is TextBlock words) words.Foreground = Theme.P.TextFaint;
            else if (part is Panel cells && (cells.GetType() == typeof(Grid) || cells.GetType() == typeof(StackPanel) || cells.GetType() == typeof(DockPanel)))
                foreach (UIElement e in cells.Children) Quiet(e); // what only lays out the line; a control is of its own kind
            else part.Opacity = StillOpacity;
        }
    }

    /// The open page's feature switches (FeatureGate), by feature: the row the 기능 page's › selects.
    private readonly Dictionary<string, Row> featureRows = new();

    /// A feature's own lines start here (FeatureHomes names where): the switch the 기능 page has for it, the same setting,
    /// and the lines after it dimmed and still while it is off (EndGate, the next group or page ends that). `also`: another
    /// feature the lines serve too (번역 serves Bloom Lens as well), which keeps them lit while it is on. `about`: what the
    /// switch says here instead of what it says on 기능. The launcher's search lists the switch on 기능 alone.
    private void FeatureGate(string filter, string key, string? also = null, LineWords? about = null)
    {
        System.Diagnostics.Debug.Assert(FeatureHomes.Page.ContainsKey(key), "a feature's lines are where FeatureHomes says");
        if (collected is null)
        {
            var f = Features.All.First(x => x.key == key);
            if (SwitchRow(f.name, about ?? FeatureWords(key, f.about), Features.On(key), v => SetFeature(key, v), filter) is { } row) featureRows[key] = row;
        }
        dimming = !Features.On(key) && !(also is not null && Features.On(also));
    }

    /// What is said of a feature: a few words only where its name says too little (Features.Brief), and with the pointer on
    /// it what a player and a timer take, which their names leave out.
    private static LineWords FeatureWords(string key, string about) => new(Features.Brief(key), key is "timers" or "player" ? about : null, about);

    /// The lines after a feature's (FeatureGate) are done, in the middle of a group.
    private void EndGate() => dimming = false;

    /// A feature on or off, from 기능 or from its switch where its lines are: its shortcuts follow, and the page is drawn
    /// again where it is scrolled to (its lines light or dim, its other switch follows while filtering).
    private void SetFeature(string key, bool on)
    {
        Features.Set(key, on);
        host.ApplyHotkeys();
        if (key == "docs") FileAssoc.Repair(); // Explorer's 연결 프로그램 follows the switch
        if (key == "board") host.SyncBoardMcp(); // the board MCP listens only while 보드 is on
        Dispatcher.BeginInvoke(RebuildInPlace);
    }

    /// 기능's line of a feature with lines elsewhere (FeatureHomes), as an add-on's line is: its switch, which takes its
    /// own click, and a ›; the rest of the line and Enter `open` those lines. While filtering ←→ switch it; on the page
    /// itself they go to the line beside it. With nothing to open the whole line is the switch's.
    private void FeatureLine(string title, LineWords about, bool on, Action<bool> set, Action? open, string filter)
    {
        Says(on);
        if (SkipControl(title, about, filter)) return;
        var sw = Toggle(on, Kept(title, on, set, alone: true), out var flip);
        var end = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        end.Children.Add(sw);
        var chevron = Theme.Glyph(G.Right, 10, Theme.P.TextFaint);
        chevron.Margin = new Thickness(14, 0, 0, 0);
        chevron.VerticalAlignment = VerticalAlignment.Center;
        end.Children.Add(chevron);
        if (open is null)
        {
            // In a mixed group the blank slot still belongs to the switch, not to a second action.
            chevron.Visibility = Visibility.Hidden;
            sw.Bind(title, flip);
            Add(title, about, end, flip, null, filter);
            return;
        }
        TakesPress(sw, flip);
        if (Add(title, about, end, open, filter.Length == 0 ? null : d =>
            {
                if (sw.On != d > 0) flip();
                return true;
            }, filter) is { } row)
            row.Cursor = Cursors.Hand;
    }

    /// A switch in a line that itself opens something: it turns for a press of its own, and not for one that began
    /// elsewhere and was let go on it.
    private static void TakesPress(Switch sw, Action flip)
    {
        sw.Cursor = Cursors.Hand;
        ButtonPress.On(sw).Click = flip;
    }

    /// The 기능 page's › : the page with the feature's lines, its switch selected and scrolled to.
    private void GoFeature(string key)
    {
        Go(FeatureHomes.Page[key]);
        Dispatcher.BeginInvoke(() => // once the page is there: from the filter it comes later (GoGroup)
        {
            if (featureRows.TryGetValue(key, out var row)) Select(row);
        }, System.Windows.Threading.DispatcherPriority.ContextIdle);
    }

    /// A line and a row of keys under it (사용할 대화), each on or off on its own; a key's name finds it too.
    private void KeyChips(string title, LineWords sub, List<(string label, bool on, Action<bool> set)> chips, string filter) =>
        Place(title, Naming(sub, chips.Select(c => c.label)), () => Line(title, sub.Shown, null, folding && filter.Length > 0, Chips(KeptChips(title, chips))), null, null, filter);

    /// `sub` of a line with `keys` on it, found by their names too.
    private static LineWords Naming(LineWords sub, IEnumerable<string> keys) => sub with { Words = string.Join(", ", keys.Prepend(sub.Words).Where(w => w is { Length: > 0 })) };

    /// 자세히 · N개: a card's last line, opening the lines folded under it (`flip`): a chevron (turned down when open), the
    /// words, and `note` after them (a summary of the folded values, or what the open lines are).
    private Row? Disclose(string title, string? note, bool open, Action flip, string filter)
    {
        Row? head = null;
        return head = Place(title, note, () => FoldLine(title, note, open), () => TurnFold(head!, open, flip), null, filter);
    }

    /// The line of a fold (Disclose), its chevron the first thing on it (TurnFold turns it) and its note the last.
    private static Row FoldLine(string title, string? note, bool open)
    {
        var r = Blank();
        r.Cursor = Cursors.Hand;
        var chevron = Theme.Glyph(open ? G.Down : G.Right, 10, Theme.P.TextDim);
        chevron.Margin = new Thickness(0, 1, 8, 0);
        r.Add(chevron, GridLength.Auto);
        r.Add(Theme.T(title, GroupSize, Theme.P.TextDim), GridLength.Auto);
        var n = Theme.T(note ?? "", AboutSize, Theme.P.TextFaint);
        n.Margin = new Thickness(12, 0, 0, 0);
        n.ToolTip = note is { Length: > 60 } ? note : null;
        r.Add(n, new GridLength(1, GridUnitType.Star));
        return r;
    }

    /// The head stays in the same place across the rebuild. Uncover the new end of its card and move everything
    /// below it by the same distance. Read the last drawn frame before a second press replaces the first.
    private void TurnFold(Row head, bool wasOpen, Action flip)
    {
        if (!Motion.ByPointer || !Motion.Moves || !head.IsVisible || HomeGlide.PartOver(stack, head) is not { } old)
        {
            flip();
            return;
        }
        int index = rows.FindIndex(line => line.row == head);
        int below = stack.Children.IndexOf(old) + 1;
        double seen = old.ActualHeight + (below < stack.Children.Count ? stack.Children[below].RenderTransform.Value.OffsetY :
            old.Clip is RectangleGeometry mask ? mask.Rect.Height - old.ActualHeight : 0);
        double angle = head.Cells.Children[0].RenderTransform is RotateTransform turning ? turning.Angle : 0;
        flip();
        if (index < 0 || index >= rows.Count || HomeGlide.PartOver(stack, rows[index].row) is not { } cardBox) return;
        UpdateLayout();
        var arrow = rows[index].row.Cells.Children[0];
        var turn = new RotateTransform();
        arrow.RenderTransformOrigin = new Point(0.5, 0.5);
        arrow.RenderTransform = turn;
        new MotionTrack().Settle(cardBox, angle + (wasOpen ? 90 : -90), d => turn.Angle = d, Motion.Quick);
        double height = cardBox.ActualHeight;
        var shift = new TranslateTransform();
        for (int i = stack.Children.IndexOf(cardBox) + 1; i < stack.Children.Count; i++)
            if (stack.Children[i].RenderTransform.Value.IsIdentity) stack.Children[i].RenderTransform = shift;
        var clip = new RectangleGeometry();
        double scale = VisualTreeHelper.GetDpi(cardBox).DpiScaleY * Theme.Scale;
        new MotionTrack().Settle(cardBox, seen - height, d =>
        {
            shift.Y = Math.Round(d * scale) / scale;
            if (shift.Y < 0)
            {
                clip.Rect = new Rect(0, 0, cardBox.ActualWidth, Math.Max(0, height + shift.Y));
                cardBox.Clip = clip;
            }
            else if (cardBox.Clip == clip) cardBox.Clip = null;
        });
    }

    /// A line made by `make`, placed like Add's: recorded while collecting, matched while filtering and laid out once every
    /// page has given its own (LayFound), else into the card (`bare`: on the page itself, under the group's title; the
    /// group's next line starts a card under it). One the filter found says with the pointer on it the words its page leaves
    /// out, as they may be what it was found by.
    private Row? Place(string title, LineWords sub, Func<Row> make, Action? toggle, Func<int, bool>? step, string filter, bool bare = false)
    {
        string? tip = Together(sub.Hover, nextTip), also = Together(sub.Also, nextAlso);
        if (collected is not null)
        {
            string[] names = [.. nextNames, .. SettingsWords.Of(title)];
            Spend();
            string? value = Said();
            if (collectPage is null || collectPage == pageKey)
                collected.Add(new SettingsCatalog.Line(title, sub.Words ?? "", groupTitle, pageKey, pageTitle) { Value = value, Also = also, Names = names, Needs = needs?.Words });
            return null;
        }
        FoundSettings.Place? at = null;
        if (filter.Length > 0)
        {
            at = listPlace ?? Find(title, sub, filter);
            if (at is not null) hits[pageKey] = hits.GetValueOrDefault(pageKey) + 1;
        }
        Spend();
        if (filter.Length > 0 ? at is null : pageKey != current || needs is not null) return null;
        if (needs is { } first)
        {
            (toggle, step) = (first.Open, null);
            make = () => NeedsLine(title, sub.Shown, first.Words);
        }
        var r = make();
        if (filter.Length > 0 && sub.Words is { } said && sub.Shown != said && tip?.Contains(said, StringComparison.Ordinal) != true) tip = Together(said, tip);
        if (tip is not null)
        {
            r.ToolTip = tip;
            ToolTipService.SetShowOnDisabled(r, true); // a line of a feature that is off (Still)
            // a screen reader has no pointer to rest on the line: it reads the words with the line's control
            var end = r.Cells.Children[^1];
            AutomationProperties.SetHelpText(end is StackPanel { Children.Count: > 0 } several ? several.Children[0] : end, tip);
        }
        if (indenting && filter.Length == 0) r.Margin = new Thickness(20, LineGap, 0, LineGap);
        if (dimming && needs is null)
        {
            Still(r);
            (toggle, step) = (null, null); // no key or arrow either
        }
        Enlist(r, title, toggle, step);
        if (at is { } place)
        {
            found.Add(new(rows[^1], place, new(pageKey, pageTitle, groupTitle), groupNote, groupButton));
            return r;
        }
        if (bare)
        {
            GroupHead();
            r.Margin = new Thickness(Side, cardTop, Side, 0);
            stack.Children.Add(r);
            card = null;
            cardTop = CardGap;
            return r;
        }
        if (groupOwn && card is null) AsTitle(r);
        var lines = Card();
        if (lines.Children.Count > 0) r.TopLine = Theme.P.Rule;
        lines.Children.Add(r);
        return r;
    }

    /// `r` is the page's next line: a click selects it and does what it does, and so does the keyboard.
    private void Enlist(Row r, string title, Action? toggle, Func<int, bool>? step)
    {
        Density(r);
        r.Clicked = () =>
        {
            Select(r);
            toggle?.Invoke();
        };
        // the keyboard moving into the line (a Tab stop inside it) selects it, so Enter and the arrows act on the line the keyboard is in
        r.GotKeyboardFocus += (_, _) => Select(r, false);
        rows.Add((r, toggle, step, groupTitle, title));
    }

    private Query? filterQuery;

    /// Where the filter is found in a line of the group being built (FoundSettings); null: nowhere.
    private FoundSettings.Place? Find(string title, LineWords sub, string filter)
    {
        if (filterQuery?.Raw != filter) filterQuery = new Query(filter);
        return FoundSettings.Find(filterQuery, FoundSettings.Target(title, sub.Words, groupTitle, pageTitle, Together(sub.Also, nextAlso), nextNames.Concat(SettingsWords.Of(title))), sub.Words);
    }

    /// A filter visits every page. Skip building controls for lines Place would discard (consume their tips too) or show
    /// without one.
    private bool SkipControl(string title, LineWords sub, string filter)
    {
        if (Record(title, sub, filter)) return true;
        if (needs is not null)
        {
            Add(title, sub, null, null, null, filter);
            return true;
        }
        if (filter.Length == 0 || Find(title, sub, filter) is not null) return false;
        Spend();
        return true;
    }

    /// Collect mode: records the line and tells the helper not to build its control (the helpers that end in Add).
    private bool Record(string title, LineWords sub, string filter)
    {
        if (collected is null) return false;
        Add(title, sub, null, null, null, filter);
        return true;
    }

    private static Switch Toggle(bool value, Action<bool> set, out Action toggle)
    {
        var sw = new Switch(value);
        toggle = () =>
        {
            sw.On = !sw.On;
            set(sw.On);
            Settings.Save();
        };
        return sw;
    }

    /// A switch at the end of its line: click or Enter flips it, and the value is saved (Toggle).
    private Row? SwitchRow(string title, LineWords sub, bool value, Action<bool> set, string filter)
    {
        Says(value);
        if (SkipControl(title, sub, filter)) return null;
        var sw = Toggle(value, Kept(title, value, set, alone: true), out var toggle);
        return Add(title, sub, sw, toggle, null, filter);
    }

    /// A segmented choice: click or ←→ picks, Enter goes round. Past `most` options (four), a list that opens under the value
    /// (Menu).
    private void Choice(string title, LineWords sub, (string value, string label)[] options, string value, Action<string> set, string filter, int most = 4, Action? kept = null)
    {
        if (options.Length > most)
        {
            Menu(title, sub, options.Select(o => (o.value, o.label, (string?)null)).ToArray(), value, set, filter, kept);
            return;
        }
        Says(options, value);
        Named(options.Select(o => o.label));
        if (SkipControl(title, sub, filter)) return;
        var seg = new Segmented(options, value, form: SegmentedForm.Line);
        var pick = Kept<string>(title, value, v =>
        {
            set(v);
            Settings.Save();
            kept?.Invoke();
        });
        seg.Picked += pick;
        Add(title, sub, seg, () => pick(seg.Cycle()), d =>
        {
            pick(seg.Step(d));
            return true;
        }, filter);
    }

    /// A choice of how something looks: its options as pictures under the line's title (PictureChoice); click or ←→
    /// picks, Enter goes round.
    /// `above`: a line of its own between the title and the pictures (정리 세기's squares).
    private void Pictures(string title, LineWords sub, (string value, string label, Func<bool, FrameworkElement> picture)[] options, string value, Action<string> set, string filter, FrameworkElement? above = null)
    {
        Says(options.Select(o => (o.value, o.label)), value);
        Named(options.Select(o => o.label));
        if (SkipControl(title, sub, filter)) return;
        var pc = new PictureChoice(options, value);
        FrameworkElement below = pc;
        if (above is not null)
        {
            var both = new StackPanel();
            both.Children.Add(above);
            both.Children.Add(pc);
            below = both;
        }
        var pick = Kept<string>(title, value, v =>
        {
            set(v);
            Settings.Save();
        });
        pc.Picked += pick;
        Place(title, sub, () => Line(title, sub.Shown, null, folding && filter.Length > 0, below), () => pick(pc.Cycle()), d =>
        {
            pick(pc.Step(d));
            return true;
        }, filter);
    }

    /// A switch whose line starts with a picture of what it turns on (AddonPictures.Thumb), the picture lit while on;
    /// without one (an add-on that ships none), a plain switch.
    private void PictureSwitch(string title, LineWords sub, Func<bool, FrameworkElement>? picture, bool value, Action<bool> set, string filter)
    {
        Says(value);
        if (SkipControl(title, sub, filter)) return;
        var sw = Toggle(value, Kept(title, value, set, alone: true), out var t);
        Place(title, sub, () => Line(title, sub.Shown, sw, folding && filter.Length > 0, null, picture is null ? null : AddonPictures.Tile(picture, value)), t, null, filter);
    }

    /// A value along a track (LevelSlider): dragging sets it as it moves, letting go saves it; ←→ step it by `step`.
    /// `kept`: after the value is let go (or stepped), what follows it (a preview drawn again). `mark`: a reading shown on
    /// the track (LevelSlider.Mark), -1 for none.
    private Row? Level(string title, LineWords sub, int value, int min, int max, int step, Func<int, string> label, Action<int> set, string filter, Action? kept = null, int mark = -1)
    {
        Says(label(value));
        if (SkipControl(title, sub, filter)) return null;
        var slider = new LevelSlider(value, min, max, label);
        AutomationProperties.SetName(slider, title);
        if (mark >= 0) slider.Mark(mark);
        var at = Here(title);
        int was = value;
        SettingsHistory.State? before = null; // … the values on the way are no steps of their own
        void Move(int v)
        {
            before ??= History.Now();
            set(v);
        }
        void Keep()
        {
            Settings.Save();
            int back = was;
            if (before is not null)
                History.Moved(at, before, () =>
                {
                    set(back);
                    kept?.Invoke();
                });
            (before, was) = (null, slider.Value);
            kept?.Invoke();
        }
        slider.Moved += Move;
        slider.Picked += _ => Keep();
        return Add(title, sub, slider, null, d =>
        {
            Move(slider.Step(d * step));
            Keep();
            return true;
        }, filter);
    }

    /// A global shortcut, pressed in (KeyRecorder): the row's Enter or a click listens for it; the line under it says when
    /// another app has the keys. `what`: what they do, or would do while none are set; its 지정 says the rest (KeyRecorder).
    private void Shortcut(string name, string title, LineWords what, string value, Action<string> set, string filter)
    {
        var sub = host.Shortcuts?.Status(name) == "taken"
            ? what with { Shown = Tr("다른 앱이 이미 쓰고 있습니다. 다른 조합을 누르세요", "Already in use by another app. Press a different combination") }
            : what; // "ok", none set, or set but not registered (its feature is off)
        SaysKeys(value);
        if (SkipControl(title, sub, filter)) return;
        var keys = new KeyRecorder(value)
        {
            Listening = on => host.Shortcuts?.Pause(on),
            Done = () => FocusFilter?.Invoke(),
            Check = combo => host.Shortcuts?.Owner(combo) is { } owner && owner != name ? Tr("Bloom에서 사용 중인 단축키입니다. 다른 조합을 누르세요.", "Already used by Bloom. Try another key combination.") : null,
        };
        keys.Picked += Kept<string>(title, value, v =>
        {
            set(v);
            Settings.Save();
            host.ApplyHotkeys();
            RebuildSoon(); // the status line under it
        });
        Add(title, sub, keys, keys.Start, null, filter);
    }

    /// A length of time on its row (보관 기간, 쉬는 대화 닫기): DurationField, the row's Enter (or a click) puts the caret
    /// in it; the page follows a change.
    private void Duration(string title, LineWords sub, int value, int max, (string key, string label, int minutes)[] units, Action<int> set, string filter)
    {
        Says(value, units);
        if (SkipControl(title, sub, filter)) return;
        var field = new DurationField(value, max, units, title) { Done = () => FocusFilter?.Invoke() };
        field.Changed += Kept<int>(title, value, v =>
        {
            set(v);
            Settings.Save();
            RebuildSoon();
        });
        Add(title, sub, field, field.FocusBox, null, filter);
    }

    /// A line of text on its row (a model name, a program's path): TextField; empty = the default.
    private void Field(string title, LineWords sub, string? value, string hint, Action<string> set, string filter, Func<string, string?>? check = null)
    {
        Says(value);
        if (SkipControl(title, sub, filter)) return;
        var field = new TextField(value, hint, name: title) { Done = () => FocusFilter?.Invoke(), Check = check };
        field.Applied += Kept<string>(title, value ?? "", v =>
        {
            set(v);
            Settings.Save();
            RebuildSoon();
        });
        Add(title, sub, field, field.FocusBox, null, filter);
    }

    /// A choice from a list that opens under the value (many options): click or Enter opens it, ←→ step.
    private void Menu(string title, LineWords sub, (string value, string label, string? sub)[] options, string value, Action<string> set, string filter, Action? kept = null)
    {
        Says(options.Select(o => (o.value, o.label)), value);
        Named(options.Select(o => o.label));
        if (SkipControl(title, sub, filter)) return;
        var dd = new Dropdown(options, value, onLine: true);
        var pick = Kept<string>(title, value, v =>
        {
            set(v);
            Settings.Save();
            kept?.Invoke();
        });
        dd.Picked += pick;
        dropdowns.Add(dd);
        Add(title, sub, dd, dd.Open, d =>
        {
            pick(dd.Step(d));
            return true;
        }, filter);
    }

    public void Build(string filter)
    {
        ScrollGlide.End(this);
        filter = filter.Trim();
        // A step can redraw the whole page. Keep the keyboard on the same named part of that line, not
        // on the window or on the first control with the same name elsewhere on the page.
        var focus = current == drawnPage && filter == lastFilter && stack.IsKeyboardFocusWithin &&
            Keyboard.FocusedElement is FrameworkElement part and not System.Windows.Controls.Primitives.TextBoxBase ? part : null;
        string? line = focus is not null && sel >= 0 && sel < rows.Count && rows[sel].row.IsKeyboardFocusWithin ? rows[sel].title : null;
        var entry = DirectorySelection();
        if (current != drawnPage || filter != lastFilter)
        {
            LeaveDirectory();
            addonStatuses.Invalidate();
            entry = null;
        }
        drawnPage = current;
        int keep = filter == lastFilter ? sel : 0;
        if (filter != lastFilter) (chanceOpen, shown) = (false, filter.Length > 0);
        lastFilter = filter;
        redrawOwed = false; // this build shows what moved
        waitingForPrograms.Clear();
        screensNow = null;
        foreach (var dd in dropdowns) dd.Close();
        dropdowns.Clear();
        stack.Children.Clear();
        densityChanges.Clear();
        rows.Clear();
        orderKeys.Clear();
        featureRows.Clear();
        pairs.Clear();
        pages.Clear();
        hits.Clear();
        heads.Clear();
        PageRoom();
        AccentRowForQa = -1; // set again only while 테마 shows the colour picker
        BuildPages(Settings.Current, filter);
        if (filter.Length > 0) LayFound();
        if (!pages.Exists(p => p.key == current))
        {
            // an add-on gone since (one taken out of user-addons), or a page asked for that never was
            (current, before) = (current.StartsWith("addon:", StringComparison.Ordinal) ? "addons" : before, "general");
            Build(filter);
            return;
        }

        if (entry is { } selected) keep = DirectoryIndex(selected);
        bool nothing = filter.Length > 0 && rows.Count == 0;
        if (nothing) LayNothing();
        ShowKeyHints?.Invoke(!nothing);
        BuildNav(filter);
        ShowHead(filter);
        if (keep == 0) ScrollToTop();
        Select(Math.Min(keep, rows.Count - 1), scroll: keep > 0, built: true); // a page opens at its top, also where its first line is further down
        if (focus is not null)
        {
            string name = AutomationProperties.GetName(focus);
            // The taskbar editor and chips sit between lines, directly in the page.
            DependencyObject? scope = line is null ? stack : sel >= 0 && sel < rows.Count && rows[sel].title == line ? rows[sel].row : null;
            if (scope is null || name.Length == 0 || MatchingPart(scope, focus.GetType(), name)?.Focus() != true) FocusFilter?.Invoke();
        }
        if (fade is null) return;
        fade.Moving = detail is not null;
        fade.Refresh();
    }

    private static FrameworkElement? MatchingPart(DependencyObject root, Type type, string name)
    {
        if (root.GetType() == type && root is FrameworkElement { Focusable: true, IsEnabled: true } part && AutomationProperties.GetName(part) == name)
            return part;
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
            if (MatchingPart(System.Windows.Media.VisualTreeHelper.GetChild(root, i), type, name) is { } found) return found;
        return null;
    }

    /// Every category in the sidebar's three sections, 데이터 and 정보 on their own at the end (one source of the lines,
    /// for Build and Collect).
    private void BuildPages(Settings s, string filter)
    {
        string basic = Tr("기본", "Basics"), tools = Tr("도구와 애드온", "Tools & Add-ons");
        var steps = new (string section, string key, Action<Settings, string> build)[]
        {
            (basic, "general", PageGeneral), (basic, "theme", PageTheme), (basic, "motion", PageMotion), (basic, "launcher", PageLauncher), (basic, "features", PageFeatures), (basic, "shortcuts", PageShortcuts),
            ("AI", "ai", PageAi), ("AI", "accounts", PageAccounts), ("AI", "mcp", PageMcp), ("AI", "notices", PageNotices),
            (tools, "tools", PageTools), (tools, "addons", PageAddons),
            ("", "data", PageData), ("", "about", PageAbout),
        };
        foreach (var (sec, key, build) in steps)
        {
            // one page collected: its step alone, an add-on's own page being made by 애드온's
            if (collectPage is { } only && key != only && !(key == "addons" && only.StartsWith("addon:", StringComparison.Ordinal))) continue;
            section = sec;
            build(s, filter);
        }
    }

    /// The page a key of an older layout went to (a search line, a notice or a QA list may still name one).
    internal static string PageOf(string key) => key switch
    {
        "performance" => "general",
        "home" or "search" => "launcher",
        "clipboard" or "screen" or "lens" or "player" => "tools",
        "taskbar" => AddonPageKey(Addons.AddonProtocol.Id),
        _ => key,
    };

    /// An add-on's own page under 애드온.
    internal static string AddonPageKey(string id) => "addon:" + id;

    /// Every line of every category as text, for the launcher's settings search (SettingsCatalog), or of the category
    /// `page` alone. Nothing is built; the pages skip what reads the disk or the PC (MCP servers, Lens files, CLIs) while
    /// this runs.
    public List<SettingsCatalog.Line> Collect(string? page = null)
    {
        collectPage = page;
        return Collect(BuildPages);
    }

    /// The tests: 설정 > 애드온's lines alone (the other pages want a started Host), for `taskbar` (a hand-made one) or the
    /// shipped one, and `listed` and `users` (hand-made ones, none by default) in place of the catalog's and the user's.
    internal List<SettingsCatalog.Line> CollectAddonsForTests(Addons.Addon? taskbar = null, IReadOnlyList<Addons.Addon>? users = null,
        IReadOnlyList<Addons.Addon>? listed = null)
    {
        taskbarAddon = taskbar;
        listedAddons = listed ?? Array.Empty<Addons.Addon>();
        userAddons = users ?? Array.Empty<Addons.Addon>();
        return Collect(PageAddons);
    }

    private List<SettingsCatalog.Line> Collect(Action<Settings, string> build)
    {
        collected = new();
        screensNow = null;
        build(Settings.Current, "");
        return collected;
    }

    /// A line of the list in from the sidebar's edges, its icon in from the line's, its words from the icon's left edge (a
    /// sub-page's words start there too).
    private const double NavInset = 10, NavPad = 7, NavWords = 23;
    private const double NavHeight = 30, SubNavHeight = 30;
    private const double NavSize = 13, SubNavSize = 13, NavNote = 12;

    /// Whether the category `parent` or one of its sub-pages is open: the list shows them then.
    private bool Unfolds(string parent) => current == parent || pages.Find(p => p.key == current).parent == parent;

    /// The categories on the left under their section names: the open one on a quiet fill, in
    /// heavier words; while filtering, how many lines each has. One with sub-pages (애드온) keeps them folded until it is
    /// open, and says so at its end; while filtering, those with lines found are there. The section with no name stands at
    /// the foot of the column, parted as the style parts things, where it stays however long the others are over it.
    private void BuildNav(string filter)
    {
        string? held = Nav.IsKeyboardFocusWithin && Keyboard.FocusedElement is DependencyObject part ? AutomationProperties.GetName(part) : null;
        bool pickerHeld = Category.IsKeyboardFocusWithin;
        var picker = new Dropdown(pages.Select(p => (p.key, p.title, p.parent is null ? null : pages.Find(a => a.key == p.parent).title)).ToArray(), current, onLine: true)
        {
            Named = Tr("분류", "Category"),
        };
        picker.Picked += key =>
        {
            Go(key);
            FocusFilter?.Invoke();
        };
        picker.TakeKeyboard();
        picker.ToolTip = pages.Find(p => p.key == current).title;
        Category.Child = picker;
        dropdowns.Add(picker);
        if (pickerHeld) picker.Focus();
        var (list, foot) = (Nav.List, Nav.Foot);
        list.Children.Clear();
        foot.Children.Clear();
        Nav.Choose(null);
        string? last = null;
        foreach (var (key, title, glyph, sec, parent, mark) in pages)
        {
            if (parent is not null)
            {
                if (filter.Length > 0 ? hits.ContainsKey(key) : Unfolds(parent)) list.Children.Add(SubNav(key, title, mark, filter));
                continue;
            }
            if (sec != last)
            {
                if (sec.Length == 0) foot.Children.Add(new PartLine { Margin = new Thickness(NavInset + NavPad, 0, NavInset + NavPad, 5) });
                else
                {
                    var head = Theme.T(sec, NavNote, Theme.P.TextOnFrame, Theme.Medium, false);
                    head.MinHeight = 18;
                    head.Margin = new Thickness(NavInset + NavPad, last is null ? 0 : 14, NavInset, 4);
                    list.Children.Add(head);
                }
                last = sec;
            }
            bool on = filter.Length == 0 && key == current;
            int count = hits.GetValueOrDefault(key);
            bool dim = filter.Length > 0 && count == 0;
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(NavWords) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var icon = Theme.Glyph(glyph, 15, on ? Theme.P.Text : Theme.P.TextOnFrame);
            icon.HorizontalAlignment = HorizontalAlignment.Left;
            icon.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(icon);
            var t = Theme.Label(title, NavSize, on ? Theme.P.Text : Theme.P.TextDim, on ? Theme.Semi : Theme.Medium, true);
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
            FrameworkElement? end = filter.Length > 0
                ? count > 0 ? Theme.Label(count.ToString(), NavNote, Theme.P.TextOnFrame) : null
                : pages.Exists(p => p.parent == key) ? Theme.Glyph(Unfolds(key) ? G.Down : G.Right, 10, Theme.P.TextOnFrame) : null;
            if (end is not null)
            {
                end.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(end, 2);
                g.Children.Add(end);
            }
            var item = new InvokeBorder(() => OpenCategory(key))
            {
                MinHeight = NavHeight,
                ToolTip = title,
                CornerRadius = Radii.Row,
                Margin = new Thickness(NavInset, 0, 8, 0),
                Padding = new Thickness(NavPad, 0, NavPad, 0),
                Background = System.Windows.Media.Brushes.Transparent,
                Opacity = dim ? 0.45 : 1,
                Cursor = Cursors.Hand,
                Child = g,
            };
            if (!on)
            {
                item.MouseEnter += (_, _) =>
                {
                    item.Background = Theme.P.Hover;
                    icon.Foreground = t.Foreground = Theme.P.Text;
                };
                item.MouseLeave += (_, _) =>
                {
                    item.Background = System.Windows.Media.Brushes.Transparent;
                    icon.Foreground = Theme.P.TextOnFrame;
                    t.Foreground = Theme.P.TextDim;
                };
            }
            NavigationButton(item, title, on);
            (sec.Length == 0 ? foot : list).Children.Add(item);
        }
        Nav.Filled(current != navPage);
        navPage = current;
        if (held is not null && MatchingPart(Nav, typeof(InvokeBorder), held)?.Focus() != true) FocusFilter?.Invoke();
    }

    private void NavigationButton(InvokeBorder button, string title, bool on)
    {
        if (on) Nav.Choose(button);
        AutomationProperties.SetName(button, title);
        if (on) AutomationProperties.SetItemStatus(button, Tr("선택됨", "Selected"));
        button.TakePointer();
        button.TakeKeyboard();
    }

    private void OpenCategory(string key)
    {
        bool keyboard = Nav.IsKeyboardFocusWithin;
        Go(key);
        if (keyboard) FocusFilter?.Invoke(); // arrows move through the newly opened page
    }

    /// A running add-on is identified by a check after its name, independently of the selected page.
    private FrameworkElement SubNav(string key, string title, System.Windows.Media.Brush? mark, string filter)
    {
        bool on = filter.Length == 0 && key == current;
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var t = Theme.Label(title, SubNavSize, on ? Theme.P.Text : Theme.P.TextDim, on ? Theme.Semi : Theme.Medium, true);
        g.Children.Add(t);
        FrameworkElement? end = filter.Length > 0
            ? Theme.Label(hits[key].ToString(), NavNote, Theme.P.TextOnFrame)
            : mark is null ? null : Theme.Glyph(G.Done, 12, Theme.P.TextDim);
        if (end is not null)
        {
            Grid.SetColumn(end, 1);
            g.Children.Add(end);
        }
        var item = new InvokeBorder(() => OpenCategory(key))
        {
            MinHeight = SubNavHeight,
            ToolTip = title,
            CornerRadius = Radii.Row,
            Margin = new Thickness(NavInset, 0, 8, 0),
            Padding = new Thickness(NavPad + NavWords, 0, NavPad + 2, 0),
            Background = System.Windows.Media.Brushes.Transparent,
            Cursor = Cursors.Hand,
            Child = g,
        };
        if (!on)
        {
            item.MouseEnter += (_, _) =>
            {
                item.Background = Theme.P.Hover;
                t.Foreground = Theme.P.Text;
            };
            item.MouseLeave += (_, _) =>
            {
                item.Background = System.Windows.Media.Brushes.Transparent;
                t.Foreground = Theme.P.TextDim;
            };
        }
        NavigationButton(item, title, on);
        return item;
    }

    /// Opens a category (clears the filter first).
    public void Go(string key)
    {
        string next = PageOf(key);
        long began = turn.Begin(this, next != current && lastFilter.Length == 0);
        int side = began == 0 ? 0 : pages.FindIndex(p => p.key == next) - pages.FindIndex(p => p.key == current);
        if (next != current) StartNaming(null);
        current = next;
        LeaveHome();
        sel = 0;
        headOf = null; // the open page gone to again is read from its first part
        if (lastFilter.Length > 0 && ClearFilter is not null) ClearFilter(); // rebuilds through the filter line
        else
        {
            lastFilter = "\0"; // a new page starts at its first line
            Build("");
        }
        turn.Show(this, began, side, vertical: true);
    }

    /// The mouse's back button: a sub-page goes to its parent, as the arrow at its top does (false: not on one, or the
    /// filter's matches are shown).
    public bool GoUp()
    {
        if (lastFilter.Length > 0 || pages.Find(p => p.key == current).parent is not { } up) return false;
        Go(up);
        return true;
    }

    private void Step(int d)
    {
        if (pages.Count == 0) return;
        int i = pages.FindIndex(p => p.key == current);
        Go(pages[((i < 0 ? 0 : i) + d + pages.Count) % pages.Count].key);
    }

    // ── dragging a line of an ordered list (검색 결과 순서) ──
    /// The grip and ▲ ▼ at the end of an ordered list's line.
    private StackPanel OrderControls(OrderedRows list, string key)
    {
        var ctl = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var grip = Theme.Glyph('\uE700', 12, Theme.P.TextFaint);
        grip.VerticalAlignment = VerticalAlignment.Center;
        grip.Margin = new Thickness(0, 0, 8, 0);
        grip.ToolTip = Tr("끌어서 순서 바꾸기", "Drag to reorder");
        ctl.Children.Add(grip);
        ctl.Children.Add(ToolUi.Button('\uE70E', Tr("위로 (Ctrl+↑)", "Move Up (Ctrl+↑)"), () => MoveOrdered(list, key, -1)));
        ctl.Children.Add(ToolUi.Button('\uE70D', Tr("아래로 (Ctrl+↓)", "Move Down (Ctrl+↓)"), () => MoveOrdered(list, key, 1)));
        return ctl;
    }

    /// An ordered list's line as placed (null: not shown): Ctrl+↑↓ moves it, and on the open page it drags.
    private void Ordered(Row? row, OrderedRows list, string key, string filter)
    {
        if (row is null) return;
        orderKeys[row] = (list, key);
        if (filter.Length == 0) WireDrag(row, list, key);
    }

    private void WireDrag(Row r, OrderedRows list, string key)
    {
        list.Rows.Add((r, key));
        r.Cursor = Cursors.SizeNS;
        Point press = default;
        RowGap? gap = null;
        bool pressed = false;
        r.MouseLeave += (_, _) =>
        {
            if (gap is null) pressed = false;
        };
        r.PreviewMouseLeftButtonDown += (_, e) =>
        {
            press = e.GetPosition(stack);
            pressed = true;
        };
        r.PreviewMouseMove += (_, e) =>
        {
            if (!pressed || e.LeftButton != MouseButtonState.Pressed) return;
            var p = e.GetPosition(stack);
            if (gap is null)
            {
                if (Math.Abs(p.Y - press.Y) < RowReorder.Threshold || !r.CaptureMouse()) return;
                gap = new RowGap(stack, list.Rows, r);
            }
            gap.Follow(p.Y, p.Y - press.Y);
        };
        r.PreviewMouseLeftButtonUp += (_, e) =>
        {
            pressed = false;
            if (gap is not { } held) return;
            e.Handled = true;
            var p = e.GetPosition(stack);
            int at = held.Follow(p.Y, p.Y - press.Y);
            gap = null;
            held.Release();
            r.ReleaseMouseCapture();
            list.MoveTo(key, at);
            Dispatcher.BeginInvoke(() =>
            {
                Build(lastFilter);
                SelectOrdered(list.Id, key);
                host.Window.Refresh(true);
                held.Land(orderKeys.Where(kv => kv.Value.list.Id == list.Id).Select(kv => (kv.Key, kv.Value.key)));
            });
        };
        r.LostMouseCapture += (_, _) =>
        {
            if (gap is null || r.IsMouseCaptured) return;
            pressed = false;
            gap.Release();
            gap.Land();
            gap = null;
        };
    }

    /// QA: the page scrolled so a group's title is near the top, the end of the group above it showing.
    public void GroupForQa(string title) => ScrollGroup(title);

    private void ScrollGroup(string title, string? setting = null)
    {
        if (heads.Find(h => h.title == title).head is not { } head) return;
        ScrollGlide.End(this);
        // A settings shortcut must move Enter and the arrow keys too, not leave them on a switch off-screen.
        int index = rows.FindIndex(r => r.group == title && (setting is null || r.title == setting));
        if (index < 0) index = rows.FindIndex(r => r.group == title);
        if (index >= 0) Select(index, scroll: false);
        MarkPart(title);
        UpdateLayout();
        double top = head.TranslatePoint(new Point(0, 0), this).Y - PartTop;
        if (index >= 0)
        {
            var row = rows[index].row;
            double bottom = row.TranslatePoint(new Point(0, row.ActualHeight), this).Y;
            top = Math.Max(top, bottom + 24 - ViewportHeight);
        }
        ScrollToVerticalOffset(VerticalOffset + top);
    }

    private void MoveOrdered(OrderedRows list, string key, int d)
    {
        list.Step(key, d);
        Build(lastFilter);
        SelectOrdered(list.Id, key);
        host.Window.Refresh(true);
    }

    /// The line of `key` in the list `id` selected again, once the page is built anew.
    private void SelectOrdered(string id, string key)
    {
        if (orderKeys.FirstOrDefault(kv => kv.Value.list.Id == id && kv.Value.key == key) is { Value.list: not null } at) Select(at.Key);
    }

    private void Select(Row row, bool scroll = true)
    {
        if (rows.FindIndex(r => r.row == row) is >= 0 and var at) Select(at, scroll);
    }

    /// An arrow's line. At the first one, what is over it shows again too, as far as the line stays in sight.
    private void SelectByKey(int i)
    {
        if (i == 0) ScrollToTop();
        Select(i);
        if (sel >= 0 && sel < rows.Count) Announcements.Say(this, rows[sel].title, "setting");
    }

    /// `scroll`: brings the row into view (not for one the keyboard is already inside, which the focus scrolls to itself).
    /// `built`: the page was only built again, so whether a line is chosen stays as it was, and so does the part its head
    /// marks; else the row is chosen now, and its part marked.
    private void Select(int i, bool scroll = true, bool built = false)
    {
        if (rows.Count == 0) return;
        sel = Math.Clamp(i, 0, rows.Count - 1);
        if (!built)
        {
            shown = true;
            MarkPart(rows[sel].group);
        }
        for (int k = 0; k < rows.Count; k++) rows[k].row.Selected = shown && k == sel;
        if (scroll) rows[sel].row.BringIntoView();
        // the keyboard elsewhere on the page (another line's chip or link, a button over the lines) goes back to the search
        // box: Enter acts on the selected line and typing goes on there
        if (Keyboard.FocusedElement is System.Windows.Media.Visual held && IsAncestorOf(held) && !rows[sel].row.IsAncestorOf(held)) FocusFilter?.Invoke();
    }

    /// There is a line the keys act on.
    private bool Chosen => shown && sel >= 0 && sel < rows.Count;

    public bool HandleKey(Key key, bool repeat = false)
    {
        // One press can close a list or act on a line, not also switch the setting now beneath it.
        if (repeat && key is Key.Enter or Key.Escape && Keyboard.FocusedElement is not TextBox { AcceptsReturn: true }) return true;
        if (dropdowns.Find(d => d.IsOpen) is { } open) return open.HandleKey(key);
        if (lineMenu is { IsOpen: true } menu) return menu.HandleKey(key);
        if (Keyboard.FocusedElement is FrameworkElement { Tag: Func<Key, bool> numberKey } own) // typing in a number field, or a control that reads its own keys
        {
            if (numberKey(key)) return true;
            // a key such a control lets go held with Ctrl is the page's (its pages, the home lines), but a text box's caret takes it
            if (own is System.Windows.Controls.Primitives.TextBoxBase || (Keyboard.Modifiers & ModifierKeys.Control) == 0) return false;
        }
        if (Keyboard.FocusedElement is KeyRecorder { IsListening: true }) return true; // a shortcut being pressed in reads its own keys
        if (Category.IsKeyboardFocusWithin && Keyboard.Modifiers == ModifierKeys.None)
        {
            if (key is Key.Up or Key.Down && Category.Child is Dropdown picker)
            {
                picker.Open();
                return true;
            }
            return false;
        }
        if (Nav.IsKeyboardFocusWithin && Keyboard.Modifiers == ModifierKeys.None)
        {
            if (key is not (Key.Up or Key.Down)) return false;
            (Keyboard.FocusedElement as UIElement)?.MoveFocus(new TraversalRequest(key == Key.Up ? FocusNavigationDirection.Up : FocusNavigationDirection.Down));
            return true;
        }
        if (key == Key.F && Keyboard.Modifiers == ModifierKeys.Control && FocusFilter is { } find)
        {
            find();
            if (Keyboard.FocusedElement is TextBox search) search.SelectAll();
            return true;
        }
        if (Head.HandleKey(key)) return true;
        if (Head.IsKeyboardFocusWithin && key is Key.Up or Key.Down) FocusFilter?.Invoke(); // down to the lines, whose keys are the search box's
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0, shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        switch (key)
        {
            case Key.Z when Keyboard.Modifiers == ModifierKeys.Control:
                return TakeBack();
            case Key.Tab when ctrl:
                Step(shift ? -1 : 1);
                return true;
            case Key.PageDown when ctrl:
                Step(1);
                return true;
            case Key.PageUp when ctrl:
                Step(-1);
                return true;
            case Key.Up when ctrl:
            case Key.Down when ctrl:
                if (Chosen && orderKeys.TryGetValue(rows[sel].row, out var line)) MoveOrdered(line.list, line.key, key == Key.Up ? -1 : 1);
                return true;
            case Key.Down:
            case Key.Up:
                int to = shown ? PairedLines.Along(Pairs(), sel, key == Key.Down ? 1 : -1) : key == Key.Down ? sel : -1;
                SelectByKey(to >= rows.Count ? 0 : to < 0 ? rows.Count - 1 : to);
                return true;
            case Key.Space when OnBlock && !TutorialParts.TakesEnter(Keyboard.FocusedElement):
                if (!repeat) rows[sel].toggle?.Invoke();
                return true;
            case Key.Enter:
                if (TutorialParts.TakesEnter(Keyboard.FocusedElement)) return false; // a chip or link with the keyboard runs itself
                if (rows.Count == 0 && lastFilter.Length > 0) NextSteps()[0].Run();
                else if (Chosen) rows[sel].toggle?.Invoke();
                return true;
            case Key.Left:
            case Key.Right:
                if (!Chosen) return false;
                if (PairedLines.Across(Pairs(), sel, key == Key.Right ? 1 : -1) is { } beside)
                {
                    SelectByKey(beside);
                    return true;
                }
                if (rows[sel].step is { } step) return step(key == Key.Right ? 1 : -1);
                return false;
        }
        return false;
    }

    /// The category the window opens on, said before the page is built the first time. One the list turns out not to have
    /// leaves the category open last (Build).
    public void OpenOn(string key) => (before, current) = (current, PageOf(key));

    /// QA: open a category by key.
    public void GoForQa(string key) => Go(key);

    internal string[] PageKeysForQa => pages.Select(p => p.key).ToArray();

    /// Whether the list has the page a key goes to (an older layout's key as PageOf maps it; an add-on's while it is
    /// listed): a page asked for from outside (SettingsHandoff) opens only then.
    public bool Has(string key)
    {
        string to = PageOf(key);
        return pages.Exists(p => p.key == to);
    }

    /// QA: selects a row (from the end when negative), which scrolls it into view.
    public void SelectForQa(int i) => Select(i < 0 ? rows.Count + i : i);
}
