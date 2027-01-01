using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Bloom.Ai;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// Views of the one window: switching, the preview pane, forms and folders.
internal sealed partial class Launcher
{
    // ── views ───────────────────────────────────────────────────────────────────────────────────
    private readonly PageTurn turn = new();

    public void Go(Mode mode, string text = "")
    {
        bool returning = mode == Mode.Root || Mode == Mode.Form && mode == form?.Back;
        bool backToHome = mode == Mode.Root && text.Length == 0 && (Mode != Mode.Root || box.Text.Length != 0);
        var press = railPress;
        EmptyHand();
        long began = turn.Begin(press is null ? content : PageOf(Mode), IsShowing && mode != Mode);
        CloseBlockMenu();
        ClosePickers();
        actions.Close();
        nextLine = text;
        SetMode(mode);
        suppressText = true;
        box.Text = text;
        box.CaretIndex = text.Length;
        suppressText = false;
        nextLine = null;
        // Solve the home with its own bands and viewport, not the tool's last measure.
        if (backToHome)
        {
            FitWorkspace();
            UpdateLayout();
        }
        if (mode is not (Mode.Chat or Mode.Board)) Refresh(false);
        UpdateChrome();
        if (backToHome && IsShowing) SettleLauncherLayout();
        if (IsShowing) FocusBox();
        // The rail is a list the page stands beside: the page comes from the side its entry lies on, as in the settings. All
        // the press has done counts towards the wait a page may take, not only what is done here.
        if (press is { } from) turn.Show(PageOf(mode), began == 0 ? 0 : from.At, from.Side, vertical: true);
        else turn.Show(content, began, returning ? -1 : 1, back: returning);
    }

    /// What a view is shown in: the board has the whole page, over the place of the others.
    private FrameworkElement PageOf(Mode mode) => mode == Mode.Board && board is not null ? board : content;

    private string? nextLine; // the search line of the view that is on its way (Go), until it is in the box

    private bool EmptyLine => string.IsNullOrWhiteSpace(nextLine ?? box.Text);

    private void SetMode(Mode mode)
    {
        if (Mode == Mode.Root) recall.Finish();
        if (Mode == Mode.Root && mode != Mode.Root) Engine.LeaveRoot();
        if (Mode == Mode.Winget && mode != Mode.Winget) Engine.LeaveWinget();
        if (Mode == Mode.Captures) LeaveCaptures();
        if (Mode == Mode.Board && mode != Mode.Board) board?.Leave();
        if (Mode == Mode.Notes && mode != Mode.Notes) LeaveNotes();
        // Chat, the board and a tool draw no list and the file view waits for its first search. None owns the last view's rows.
        if (mode != Mode && (mode is Mode.Chat or Mode.Files or Mode.Board || View(mode).Tool is not null))
        {
            DropResults(now: true);
            if (mode == Mode.Files) ShowPreview(null);
        }
        if (mode == Mode.Clipboard) EnterClipTab(Mode);
        ClosePast(now: mode != Mode.Chat); // into another conversation it goes back as the chat comes up
        HostTool(mode);
        if (mode == Mode.Notes && Mode != Mode.Notes) EnterNotes();
        Mode = mode;
        emptyWords = null;
        scroll.Visibility = mode is Mode.Chat or Mode.Form ? Visibility.Collapsed : Visibility.Visible;
        listArea.Visibility = mode == Mode.Form || hosted is not null ? Visibility.Collapsed : Visibility.Visible;
        box.Visibility = lineBox.Visibility = mode == Mode.Form || View(mode).NoLine ? Visibility.Collapsed : Visibility.Visible;
        bool cal = mode == Mode.Calendar;
        Grid.SetColumn(listArea, cal ? 1 : 0);
        SetStage(StageOn);
        SetTopArea(mode);
        month.Visibility = cal ? Visibility.Visible : Visibility.Collapsed;
        if (cal) calDay = DateTime.Today;
        SetColumns();
        if (mode != Mode.Form) CloseForm();
        chat.Visibility = mode == Mode.Chat ? Visibility.Visible : Visibility.Collapsed;
        if (mode == Mode.Chat || hosted is not null) contentCard.Bare = false; // any other view's comes with its list (Render)
        LeaveChat(host.Chats, thread, mode);
        if (mode != Mode.Chat)
        {
            chatTick.Stop();
            chat.LetGo(); // collapsed until ShowChat draws it again
            attachment = null;
            attachedImage = null;
            attachedFiles.Clear();
            chat.ShowPending(attachedFiles, Unattach);
        }
        work.Working = false;
        UpdateChrome();
        host.SyncAlarm();
    }

    /// The view's two columns: the list and its preview, the calendar's month and its list, or the list alone.
    private void SetColumns()
    {
        bool split = Split, beside = split;
        var (listShare, previewShare) = View(Mode).WideList ? (LauncherSpace.WideListShare, LauncherSpace.SidePreviewShare) : (LauncherSpace.ListShare, LauncherSpace.PreviewShare);
        content.ColumnDefinitions[0].Width = new GridLength(beside ? listShare : 1, GridUnitType.Star);
        content.ColumnDefinitions[1].Width = beside ? new GridLength(previewShare, GridUnitType.Star) : new GridLength(0);
        CalendarColumns(Mode == Mode.Calendar);
        previewFrame.Visibility = beside ? Visibility.Visible : Visibility.Collapsed;
        ClearResult(); // another view's: what comes next is drawn for the row chosen there
        Turn(!split ? null : Mode == Mode.Notes ? notePage : preview);
        if (!split) ShowPreview(null);
    }

    /// Going to a view other than the chat (Esc to home, another list) ends the quick chat's unsent process, or the start
    /// still waiting: the chat is no longer likely to send.
    internal static void LeaveChat(Chats chats, ChatThread? quick, Mode now)
    {
        if (now != Mode.Chat && quick is not null) chats.CancelPreStart(quick);
    }

    public void ShowChat(ChatThread t, string? draft = null, (string title, string url, string text)? page = null, string? image = null)
    {
        if (!t.TryLoad()) return;
        if (thread is not null && !ReferenceEquals(thread, t))
        {
            host.Chats.CancelPreStart(thread);
            if (t.Messages.Count > 0) // files waiting for one conversation never go to another; a new one takes them along
            {
                attachedFiles.Clear();
                chat.ShowPending(attachedFiles, Unattach);
            }
        }
        thread = t;
        host.Chats.PreStart(t); // likely to send: its process starts now, unsent
        quickBusy = t.Busy;
        quickUnseen = false;
        attachment = page;
        attachedImage = image;
        Go(Mode.Chat, draft ?? "");
        quickTypedFor = box.Text.Length > 0 ? Ai.T3Chats.QuestionId(t) ?? "" : null;
        HoldFolder();
        chat.Show(t);
        if (IsShowing) chatTick.Start(); // hidden, nothing is drawn: Summon starts it (ResumeChat)
        UpdateChrome();
    }

    /// The launcher opens again on the quick chat it was hidden with: what the answer wrote meanwhile is drawn before the
    /// window shows (Dismiss stopped the updates; ChatChanged kept note of them), and the updates go on. An empty one
    /// begun before T3 was turned on or off is begun again on the side in use; what is typed and attached stays.
    private void ResumeChat()
    {
        if (thread is { T3: null, Messages.Count: 0 } old && AiModels.IsT3(old.Model) != T3Session.On)
        {
            host.Chats.CancelPreStart(old);
            thread = host.Chats.New();
            host.Chats.PreStart(thread);
            chat.Show(thread);
        }
        if (chatDirty && thread is not null)
        {
            chatDirty = false;
            chat.UpdateNow(thread);
        }
        PaintNewChat();
        UpdateChrome(); // the chips, the footer and the working line as the conversation is now
        chatTick.Start();
    }

    /// A CLI session started or ended: the quick chat's 세션 종료 chip follows.
    public void SessionsChanged()
    {
        if (Mode == Mode.Chat) UpdateChrome();
    }

    public void ChatChanged(ChatThread t)
    {
        if (Mode == Mode.Chat && !ReferenceEquals(t, thread)) ShowPastTab(); // it may wait for an answer now
        if (!ReferenceEquals(t, thread)) return;
        QuickChanged(t);
        if (Mode == Mode.Chat) chatDirty = true;
        PaintNewChat(); // on another AI now
    }

    public void DataChanged()
    {
        if (!IsShowing) return;
        if (Held)
        {
            refreshAfterHold = true;
            return;
        }
        if (Mode == Mode.Chat) PaintNewChat();
        if (View(Mode).Live) Refresh(true);
    }

    /// Once a second (Host): the live accessories (a timer's time left) on the rows shown.
    public void TickLive()
    {
        if (!IsShowing) return;
        foreach (var r in rows) r.Tick?.Invoke();
        if (showInsights) insightClock?.Invoke();
        resultPane?.Tick();
    }

    /// The calendar on another day (click, ←→, PgUp/PgDn, Home).
    private void CalendarGo(DateTime day)
    {
        calDay = day.Date;
        Refresh(false);
    }

    public void CalendarGoForQa(DateTime day) => CalendarGo(day);

    public void ScrollForQa(double y) => scroll.ScrollToVerticalOffset(y);

    /// The ids of the rows shown, top to bottom (QA).
    public List<string> ResultIdsForQa() => rows.ConvertAll(r => r.Item?.Id ?? "");

    /// Each row's icon as QA lists it: the picture file's name, or "glyph".
    public List<string> RowIconsForQa() => rows.ConvertAll(r => r.Item?.Icon.ShellPath is { } p ? System.IO.Path.GetFileName(p) : "glyph");

    /// The home's week strip: the calendar on that day.
    public void OpenCalendar(DateTime day)
    {
        Go(Mode.Calendar);
        CalendarGo(day);
    }

    /// A preview at the right: the views that always have one, and a typed search.
    private bool Split => emptyWords is null && (View(Mode).Split || ResultsBeside);

    private PreviewLoader? previewLoader;
    private ResultItem? previewOf; // the row whose file previewLoader is reading

    private void DisposePreview() => previewLoader?.Dispose();

    /// The row's file, clip or symbol in PreviewPane; a typed search's other results: Launcher.ResultPreview.cs.
    private void ShowDetail(ResultItem? item)
    {
        string? id = item is null || (item.Detail is null && item.ReadDetail is null) ? null : item.PreviewKey ?? item.Id;
        if (id is not null && id == previewId) return; // the same row after a refresh
        previewId = id;
        previewLoader?.Invalidate();
        previewOf = null;
        if (item?.ReadDetail is { } read)
        {
            preview.Show(null, item); // stop the previous video/decode while the selected file is read
            previewOf = item;
            if (IsShowing)
            {
                previewLoader ??= new PreviewLoader(Dispatcher, () => IsShowing, d => preview.Show(d, previewOf));
                _ = previewLoader.Request(read);
            }
            else previewId = null; // reopening the same row must still start its preview
            return;
        }
        Detail? d = null;
        try
        {
            d = item?.Detail?.Invoke();
        }
        catch (Exception e)
        {
            Log.Error("preview " + item?.Id, e);
        }
        preview.Show(d, id is null ? null : item);
    }

    /// A favorites folder's apps, as a list to pick from.
    public void OpenGroup(string id)
    {
        if (!IsShowing) host.Summon();
        groupId = id;
        Go(Mode.Group);
    }

    /// A favorites folder's icon: one of the work glyphs, a file, or back to the small icons inside.
    public void PickGroupIcon(string id)
    {
        if (Favorites.Group(id) is not { } g) return;
        void Set(string? icon)
        {
            Favorites.SetGroupIcon(id, icon);
            Refresh(true);
        }
        var list = Engine.GroupGlyphs.Select(x => new ActionItem
        {
            Title = x.name,
            Glyph = x.glyph,
            StayOpen = true,
            Run = () => Set($"glyph:{(int)x.glyph:X4}"),
        }).ToList();
        // the picture icons (and AI drawing) live here too, so the folder's own menu has one icon line
        list.Insert(0, new ActionItem { Title = Tr("아이콘 그림 고르기…", "Choose Icon Graphic…"), Glyph = G.Palette, StayOpen = true, Run = () => PickPicture(id, g.Title) });
        list.Add(new ActionItem { Title = Tr("파일에서 고르기… (이미지, 아이콘, 프로그램)", "Choose from file… (image, icon, program)"), Glyph = G.Folder, StayOpen = true, Run = () => PickIconFile(id) });
        if (g.Icon is not null) list.Add(new ActionItem { Title = Tr("기본으로 (안의 앱 아이콘)", "Reset to Default (App Icons Inside)"), Glyph = G.Refresh, StayOpen = true, Run = () => Set(null) });
        actions.Open(Tr($"‘{ClipText(g.Title, 16)}’ 아이콘", $"‘{ClipText(g.Title, 16)}’ Icon"), list);
    }

    /// The launcher steps aside for the file dialog (it hides when another window takes the focus).
    private void PickIconFile(string id)
    {
        Dismiss();
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = Tr("폴더 아이콘으로 쓸 파일", "Select File for Folder Icon"),
            Filter = Tr("이미지, 아이콘, 프로그램|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp;*.ico;*.exe;*.lnk|모든 파일|*.*", "Images, icons, programs|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp;*.ico;*.exe;*.lnk|All files|*.*"),
        };
        bool ok = dlg.ShowDialog() == true;
        host.Summon();
        if (!ok) return;
        Favorites.SetGroupIcon(id, dlg.FileName);
        Go(Mode.Root);
    }

    private void SetBox(string text)
    {
        suppressText = true;
        box.Text = text;
        box.CaretIndex = text.Length;
        suppressText = false;
        UpdateChrome();
    }
}
