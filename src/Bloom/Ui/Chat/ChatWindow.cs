using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using Bloom.Ai;
using Bloom.App;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// AI 채팅 in a window of its own (taskbar, Alt+Tab, resizable; opened maximized or as last left, ChatWindow.Place):
/// the side at the left (ChatWindow.Side: 새 대화, 대화 찾기 and 디자인 실험실 over Bloom's chats and T3's threads,
/// ChatWindow.Sessions, with the account at its foot, ChatWindow.Account), the open conversation at the right under its
/// head with its name and actions, the composer under it with the folder and model chips (ChatWindow.Composer,
/// ChatWindow.Pickers), and beside it the conversation's questions (ChatWindow.Rail). A chat nothing has been asked in
/// has a page of its own round the same composer (ChatWindow.New). The widths follow the window's (ChatLayout). The
/// side's lab line lays 디자인 실험실's page over the whole window (ChatWindow.Lab). The same conversations as the
/// launcher's quick chat (Tab): what is asked there shows here, and either side goes on with it. Files and pictures: the
/// 📎 button or Ctrl+O, dropping them on the window, Ctrl+V.
/// The window draws its own caption on Bloom's glass (WindowCaption): the top of the side and the conversation's head
/// are the handle to drag it by, with the window buttons at the head's right end (WindowButtons); a switch of style
/// rebuilds it in place.
internal sealed partial class ChatWindow : Window, IChatHost
{
    private readonly Host host;
    private readonly FitGrid root = new() { Background = Theme.P.Solid };
    private readonly Grid main = new();

    /// The plane the side lies on, all of the window; and the sheet the conversation lies on over it. The lab's page has
    /// neither (DressPage).
    private readonly SmoothBorder plane = new() { IsHitTestVisible = false };
    private readonly SmoothBorder paper = new();

    /// The line between the side and a sheet that reaches the window's edges.
    private readonly Border paperDivider = new() { BorderThickness = new Thickness(ChatLayout.EdgeLine, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false };
    private readonly WindowCaption chrome;
    private readonly ChatView chat;
    private readonly TextBlock title = Theme.T("", NameSize, Theme.P.Text, Theme.Medium);
    private readonly TextBlock where = Theme.T("", GroupSize, Theme.P.TextFaint, Theme.Regular);

    /// AI 채팅 and a stroke before the name, where the name leaves room for them.
    private readonly StackPanel crumb = new() { Orientation = Orientation.Horizontal };

    /// 답변 대기 beside the name while the conversation waits on the user.
    private readonly SmoothBorder waiting = WaitTone.Badge(TaskTone.Reply);

    private readonly StackPanel tools = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
    private readonly ToastCard toastCard = new() { Padding = new Thickness(14, 7, 14, 8), Margin = new Thickness(0, 0, 0, 10) };
    private readonly List<string> files = new();
    private ChatThread thread;
    private string shownTitle = "";

    /// The reading line's width and the rail's for the window's width now (ChatLayout).
    private ChatLayout layout = ChatLayout.Narrow;

    private readonly ColumnDefinition sideColumn = new() { Width = new GridLength(ChatLayout.SideOf(WindowWide)) };
    private SmoothBorder composerCard = null!;

    /// The window as it first opens un-maximized: as large as the launcher.
    private const double WindowWide = 1240, WindowTall = 796;

    /// The conversation's head, the band that drags the window while it shows (with the plane over the sheet), and its
    /// words: the name, and the group after it.
    private const double BarHeight = 50, Caption = ChatLayout.Edge + BarHeight;
    private const double NameSize = 13, GroupSize = 12;
    private readonly RowDefinition barRow = new() { Height = new GridLength(BarHeight) };

    /// Under the head only while the conversation runs on past it.
    private readonly PartLine headLine = new() { Visibility = Visibility.Hidden };

    /// The conversation's head: its name, its actions and the window buttons.
    private readonly Grid threadBar = new();

    /// The head's right end in from the window's edge, the window buttons after the actions, and the parts beside the name.
    private const double ButtonsGap = 6, NameGap = 12;
    private const double BarEnd = 8;

    /// The stroke from the words at either side of it, and the least room for the names with what is before them.
    private const double CrumbGap = 10, CrumbRoom = 300;

    public ChatWindow(Host host, ChatThread first)
    {
        this.host = host;
        thread = AvailableOrNew(first);
        Title = Tr("Bloom AI 채팅", "Bloom AI Chat");
        Width = WindowWide;
        Height = WindowTall;
        MinWidth = 780;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        Background = Theme.P.Solid;
        Shots.TrackIcon(this);
        chrome = new WindowCaption(this, root, () => labSide ? StudioLook.Top : Caption);

        root.ColumnDefinitions.Add(sideColumn);
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumnSpan(plane, 2);
        root.Children.Add(plane);
        root.Children.Add(BuildSide());

        // right: the conversation's head, the conversation, the composer, and what a new chat has under it
        main.RowDefinitions.Add(barRow);
        main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        main.RowDefinitions.Add(talkRow);
        main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        main.RowDefinitions.Add(newRow);
        threadBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        threadBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        threadBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        // Reserve the badge first. The chat's name gets the rest before the group takes any of it.
        var names = new DockPanel { VerticalAlignment = VerticalAlignment.Center, ClipToBounds = true, Margin = new Thickness(0, 0, NameGap, 0) };
        where.Margin = waiting.Margin = new Thickness(NameGap, 0, 0, 0);
        var mainName = new DockPanel();
        DockPanel.SetDock(waiting, Dock.Right);
        mainName.Children.Add(waiting);
        mainName.Children.Add(title);
        var stroke = Theme.T("/", NameSize, Theme.P.TextFaint, Theme.Regular, false);
        stroke.Margin = new Thickness(CrumbGap, 0, CrumbGap, 0);
        crumb.Children.Add(Theme.T(Tr("AI 채팅", "AI Chat"), NameSize, Theme.P.Text, Theme.Medium, false));
        crumb.Children.Add(stroke);
        names.Children.Add(crumb);
        names.Children.Add(mainName);
        names.Children.Add(where);
        names.SizeChanged += (_, e) => crumb.Visibility = e.NewSize.Width < CrumbRoom ? Visibility.Collapsed : Visibility.Visible;
        where.SizeChanged += (_, e) => where.Visibility = e.NewSize.Width < 120 ? Visibility.Hidden : Visibility.Visible;
        threadBar.Children.Add(names);
        Grid.SetColumn(tools, 1);
        threadBar.Children.Add(tools);
        chrome.Buttons.Margin = new Thickness(ButtonsGap, 0, 0, 0);
        Grid.SetColumn(chrome.Buttons, 2);
        threadBar.Children.Add(chrome.Buttons);
        // the bar is the window's caption: its buttons still take clicks
        WindowChrome.SetIsHitTestVisibleInChrome(tools, true);
        main.Children.Add(threadBar);
        Grid.SetRow(headLine, 1);
        main.Children.Add(headLine);

        chat = new ChatView(host, this) { EmptyFor = Greeting };
        Grid.SetRow(chat, 2);
        main.Children.Add(chat);
        Grid.SetRow(newPage, 4);
        main.Children.Add(newPage);
        var rail = BuildRail();
        Grid.SetRow(rail, 2);
        main.Children.Add(rail);

        composerCard = BuildComposer();
        Grid.SetRow(composerCard, 3);
        main.Children.Add(composerCard);

        Grid.SetRow(toastCard, 2);
        main.Children.Add(toastCard);
        paper.Child = WithDetail();
        Grid.SetColumn(paper, 1);
        root.Children.Add(paper);
        Grid.SetColumn(paperDivider, 1);
        root.Children.Add(paperDivider);
        // once the window's own frame is off (chrome's handler, before this one): the conversation is laid out for the
        // width it stays at, not for the one Windows' frame leaves first
        SourceInitialized += (_, _) =>
        {
            DressPage(); // whether the glass shows is known now
            Content = root;
        };
        Theme.Scaled(this, root); // 설정 > 테마 > 글자와 창 크기
        root.Fit = FitSide;
        root.SizeChanged += (_, _) => ApplyLayout();
        main.SizeChanged += (_, _) => LayPage();
        LayPage(); // before the first layout, which would else measure the whole conversation once more for its insets
        chat.Scrolled += () =>
        {
            PaintHeadLine();
            PaintRail();
        };

        PreviewKeyDown += OnKey;
        AllowDrop = true;
        DragOver += (_, e) =>
        {
            e.Effects = draggedThread is not null && !labSide ? DragThread(e, false)
                : IncomingDrop.HasFiles(e.Data) ? IncomingDrop.Effect(e.AllowedEffects) : DragDropEffects.None;
            e.Handled = true;
        };
        DragLeave += (_, _) => Mark(null);
        Drop += (_, e) =>
        {
            e.Effects = DragDropEffects.None;
            if (draggedThread is not null && !labSide) e.Effects = DragThread(e, true);
            else if (IncomingDrop.Files(e) is { } paths && (labSide ? LabTake(paths) : Attach(paths)))
                e.Effects = IncomingDrop.Effect(e.AllowedEffects);
            e.Handled = true;
        };
        flush.Tick += (_, _) => Flush();
        host.Chats.Updated += OnUpdated;
        host.Chats.SessionsChanged += OnSessions;
        host.Chats.GroupsChanged += OnSessions;
        host.Chats.UsageChanged += OnUsage;
        host.Chats.T3.ListChanged += OnT3List;
        host.Chats.T3.ConnectionChanged += OnT3Connection;
        host.Chats.T3.Noted += OnT3Note;
        Notices.TurnsChanged += OnTurns;
        AiUsage.Updated += OnAccounts;
        chat.OpenHandoff = OpenHandoff;
        Activated += (_, _) =>
        {
            WatchT3();
            if (T3.Present) T3.Forward();
        };
        Deactivated += (_, _) => WatchT3();
        StateChanged += (_, _) => OnSeen();
        IsVisibleChanged += (_, _) => OnSeen();
        GptCatalog.Updated += OnCatalog;
        ClaudeCatalog.Updated += OnCatalog;
        ApiCatalog.Updated += OnCatalog;
        OmpCatalog.Updated += OnCatalog;
        Theme.Changed += OnTheme;
        UiStyle.Changed += OnStyle;
        LabStore.ListingChanged += OnLabChanged;
        Core.Settings.Saved += OnSettingsSaved;
        Core.Settings.Saved += OnT3Settings;
        StateChanged += (_, _) =>
        {
            KeepState();
            DressPage(); // square corners while it is maximized
        };
        Closing += (_, e) =>
        {
            KeepBounds();
            HideWhileLabWorks(e);
        };
        Closed += (_, _) =>
        {
            ClosePickers();
            CloseLab();
            LabStore.ListingChanged -= OnLabChanged;
            Core.Settings.Saved -= OnSettingsSaved;
            Core.Settings.Saved -= OnT3Settings;
            UiStyle.Changed -= OnStyle;
            host.Chats.CancelPreStart(thread);
            flush.Stop();
            host.Chats.Updated -= OnUpdated;
            host.Chats.SessionsChanged -= OnSessions;
            host.Chats.GroupsChanged -= OnSessions;
            host.Chats.UsageChanged -= OnUsage;
            host.Chats.T3.ListChanged -= OnT3List;
            host.Chats.T3.ConnectionChanged -= OnT3Connection;
            host.Chats.T3.Noted -= OnT3Note;
            host.Chats.T3.Watch(null, false, false);
            Notices.TurnsChanged -= OnTurns;
            AiUsage.Updated -= OnAccounts;
            GptCatalog.Updated -= OnCatalog;
            ClaudeCatalog.Updated -= OnCatalog;
            ApiCatalog.Updated -= OnCatalog;
            OmpCatalog.Updated -= OnCatalog;
            Theme.Changed -= OnTheme;
        };
        ApplyStyle();
        chrome.Apply();
        root.Loaded += (_, _) => input.Focus(); // the content's, which may come after the window's
        if (T3.Present) _ = T3.Refresh(projects: true);
        Open(thread);
    }

    // On first open and after deletion there is no previous draft to keep showing. Never bind the
    // composer to an unreadable transcript: sending would clear its input before the read could fail.
    private ChatThread AvailableOrNew(ChatThread? candidate) =>
        candidate is not null && candidate.TryLoad() ? candidate : host.Chats.New();

    /// Shows a conversation (from the side list, the launcher or a command) and puts the cursor in the composer; on the
    /// lab side the list turns back to the conversations.
    public void Open(ChatThread t)
    {
        if (!t.TryLoad()) return;
        if (labSide) SetSide(false);
        ShowThread(t);
    }

    /// The conversation in the chat side's place, whichever side shows.
    private void ShowThread(ChatThread t, bool removed = false)
    {
        ClosePickers();
        bool another = !ReferenceEquals(thread, t);
        if (another)
        {
            var previous = thread;
            host.Chats.CancelPreStart(previous);
            thread = t;
            SwitchInput(previous, removed);
        }
        host.Chats.PreStart(t); // likely to send: its process starts now, unsent
        host.Chats.RefreshUsage(t); // a chat whose omp is running shows its numbers now, not after its next answer
        if (t.T3 is { ViewOnly: true }) files.Clear(); // an Antigravity thread takes nothing
        ShowFiles(); // also remove the previous thread's chips
        WatchT3();
        chat.Show(t);
        Header();
        BuildList();
        if (another) ShowOpenRow();
        PaintRail();
        if (!labSide) input.Focus();
    }

    /// What was typed and attached in the quick chat before it moved here (Ctrl+Shift+O).
    public void Draft(string? text, IReadOnlyList<string>? more)
    {
        if (text is { Length: > 0 })
        {
            // The quick chat's draft follows what was already typed in this conversation.
            input.Text = input.Text.Length > 0 ? input.Text + Environment.NewLine + text : text;
            input.CaretIndex = input.Text.Length;
        }
        if (more is { Count: > 0 }) Attach(more);
    }

    /// Conversations were deleted (here or in the launcher): off the list, and if the open one went, the last one opens.
    public void Removed(IReadOnlyList<ChatThread> gone)
    {
        foreach (var t in gone)
        {
            marks.Remove(t);
            drafts.Remove(t);
        }
        if (gone.Contains(thread)) ShowThread(AvailableOrNew(host.Chats.Latest), removed: true);
        else BuildList();
    }

    public void Capture(string file) => Shots.Save(root, file);

    public void FindForQa(string text)
    {
        ShowFind(true);
        find.Text = text;
    }

    // ── IChatHost ───────────────────────────────────────────────────────────────────────────────
    public string? AttachedImage => null;

    public void ShowChat(ChatThread t) => Open(t);

    public void ShowThreads() => ShowFind(true);

    public void SendChat()
    {
        // a T3 thread takes words while it works (they steer its turn); a new one being made doesn't
        if (thread.Busy && thread.T3 is not { ThreadId: not null }) return;
        if (thread.T3 is not null && input.Text.Trim().Length == 0 && files.Count == 0) return;
        if (thread.T3 is { ViewOnly: true })
        {
            ShowToast(T3Threads.ViewOnlyNote); // an Antigravity thread: what was typed stays
            return;
        }
        string text = input.Text.Trim();
        if (text.Length == 0) text = ChatAttach.DefaultText(false, files.Count > 0);
        if (text.Length == 0) return;
        if (IsT3Chat)
        {
            if (T3Chats.ReplyChanged(thread, ref typedFor))
            {
                ShowToast(T3Chats.QuestionChanged);
                return;
            }
            if (files.Count > 0 && T3Chats.QuestionId(thread) is not null)
            {
                ShowToast(T3Chats.AnswerFirst);
                return;
            }
            if (checkingSend) return;
            if (T3Online == false) Header();
            else _ = ConfirmT3Send(thread, text);
            return;
        }
        SubmitChat(text);
    }

    private void SubmitChat(string text)
    {
        var sending = files.ToList();
        files.Clear();
        ShowFiles();
        input.Clear();
        if (thread.T3 is not null && sending.Count > 0)
        {
            _ = SendT3Files(thread, text, sending);
            return;
        }
        var owner = thread;
        host.Chats.Send(owner, text, files: sending, note: message =>
        {
            if (IsVisible && !labSide && ReferenceEquals(thread, owner)) ShowToast(message);
        });
        chat.Show(thread);
        Header();
        BuildList();
    }

    public void PickFiles()
    {
        if (thread.T3 is { ViewOnly: true })
        {
            ShowToast(T3Threads.ViewOnlyNote);
            return;
        }
        if (ChatAttach.Pick(this) is { } picked) Attach(picked);
        input.Focus();
    }

    /// Ctrl+Shift+M: the account and provider list at the foot of the list.
    public void SwitchProvider()
    {
        if (IsT3Chat) PickModel();
        else OpenAccounts();
    }

    /// Ctrl+E: the model's levels in turn.
    public void CycleEffort()
    {
        if (IsT3Chat) { PickModel(); return; }
        string model = AiModels.Normalize(thread.Model);
        var account = ChatSides.AccountFor(thread, model);
        if (!AiModels.HasEffort(model, account)) return;
        Chats.SetEffort(thread, AiModels.Next(AiModels.Efforts(model, account), Chats.EffortOf(thread)));
        ShowToast(Tr($"생각 수준: {AiModels.EffortName(Chats.EffortOf(thread))}", $"Thinking effort: {AiModels.EffortName(Chats.EffortOf(thread))}"));
        host.Chats.Chosen(thread);
        Header();
    }

    public void FocusComposer()
    {
        input.Focus();
        Keyboard.Focus(input);
    }

    public void ShowToast(string text) => toastCard.Say(text);

    // ── the conversation's head: its name, 답변 대기, its group, T3에서 이어 하기 or T3에서 열기, ⋯ ─────
    private void Header()
    {
        PaintSideLines();
        PaintPage();
        PaintT3Notice();
        PaintComposer();
        PaintAccount();
        FollowDetail();
        waiting.Visibility = Waiting(thread) ? Visibility.Visible : Visibility.Collapsed;
        if (labSide) return; // the lab's page has its own top line
        PaintHeadLine();
        int key = tools.Children.OfType<UIElement>().ToList().FindIndex(b => b.IsKeyboardFocused);
        if (thread.T3 is not null) T3Header();
        else BloomHeader();
        tools.Children.Add(detailKey);
        // its keys are made anew: the one in the same place takes the keyboard, or the composer
        if (key >= 0 && tools.Children.OfType<UIElement>().ElementAtOrDefault(key)?.Focus() != true) input.Focus();
    }

    private void BloomHeader()
    {
        string group = host.Chats.GroupOf(thread)?.Name ?? "";
        shownTitle = BloomTitleKey(thread);
        title.Text = NameOf(thread);
        where.Text = IsT3Chat ? "" : group;
        where.ToolTip = where.Text.Length > 0 ? group : null;
        tools.Children.Clear();
        if (IsT3Chat && thread is { SessionProvider: "t3", SessionId: { } id } && !ApprovalShows(thread))
            tools.Children.Add(OpenT3Button(id));
        tools.Children.Add(gaugeBox);
        Gauge();
        if (!IsT3Chat && thread.Messages.Count > 0 && T3.Present)
            tools.Children.Add(HeadKey.Make(G.NewWindow, Tr("T3에서 이어 하기", "Continue in T3"), Tr("이 대화를 담아 새 T3 스레드를 만듭니다", "Starts a new T3 thread with this chat"), StartHandoff));
        if (thread.Messages.Count > 0) tools.Children.Add(HeadKey.More(Tr("더보기", "More"), b => menu.Open(ThreadActions(thread, b), b)));
    }

    private void PaintHeadLine() => headLine.Visibility = labSide ? Visibility.Collapsed
        : chat.ScrollState.Offset > 0.5 ? Visibility.Visible : Visibility.Hidden;

    /// The approval itself already carries the way to this thread in T3.
    private static bool ApprovalShows(ChatThread t) => t.Messages.LastOrDefault() is { ApprovalWait: true, Question: null };

    /// Whether a conversation waits on the user: an answer, or a yes to something it wants to do.
    private bool Waiting(ChatThread t) => Engine.Waits(t) || t.T3?.ThreadId is { } id && T3.Rows.Find(r => r.Id == id) is { Waits: true };

    /// 세션 종료 on a conversation: its CLI closes; when it is the open one, a new chat takes its place (it stays in the
    /// list, and its next message resumes the session).
    private void EndSession(ChatThread t)
    {
        host.Chats.EndSession(t);
        if (ReferenceEquals(t, thread)) Open(host.Chats.New());
    }

    // ── keys ────────────────────────────────────────────────────────────────────────────────────
    private void OnKey(object sender, KeyEventArgs e)
    {
        if (Hotkeys.AltGr(Keyboard.Modifiers)) return;
        if (renaming is { IsKeyboardFocused: true } || handoff is not null) return; // their own Enter and Esc
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0, shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        // Choosing a result and leaving search must not also send a draft or stop a running reply.
        if (e.IsRepeat && (key == Key.Escape || key == Key.Enter && !shift && !ctrl && (e.OriginalSource == input || e.OriginalSource == find)))
        {
            e.Handled = true;
            return;
        }
        // an open menu or list takes the keys
        if (PickerKey(e, key)) return;
        if (menu.HandleKey(key) || picker.HandleKey(key) || accounts.HandleKey(key))
        {
            e.Handled = true;
            return;
        }
        if (SelectKey(key, e))
        {
            e.Handled = true;
            return;
        }
        if (labSide)
        {
            e.Handled = LabKey(key, ctrl); // the conversation's keys are not the lab's
            return;
        }
        Action? run = key switch
        {
            Key.Escape when find.IsKeyboardFocused && find.Text.Length > 0 => () => find.Clear(),
            Key.Escape when find.IsKeyboardFocused => () =>
            {
                ShowFind(false);
                input.Focus();
            }
            ,
            // a T3 thread's turn is stopped only when the send key would stop it: not while it asks, nor with words typed
            Key.Escape when Stops => () => host.Chats.Stop(thread),
            Key.OemPeriod when ctrl && Stops => () => host.Chats.Stop(thread),
            Key.C when ctrl && shift && thread.Messages.LastOrDefault(m => m.Role == "assistant" && m.Text.Length > 0) is { } last => () =>
            {
                Launch.Copy(last.Text);
                ShowToast(Tr("답변 복사 완료", "Reply copied"));
            }
            ,
            Key.N when ctrl && shift && T3.Present => () => Open(T3.Draft()),
            Key.N when ctrl => () => Open(host.Chats.New()),
            Key.O when ctrl => PickFiles,
            Key.F when ctrl => ShowThreads,
            Key.L when ctrl => ShowThreads,
            Key.M when ctrl && shift => SwitchProvider,
            Key.M when ctrl => PickModel,
            Key.E when ctrl => CycleEffort,
            _ => null,
        };
        if (run is null) return;
        run();
        e.Handled = true;
    }

    // ── attachments ─────────────────────────────────────────────────────────────────────────────
    private bool Attach(IEnumerable<string> paths)
    {
        if (thread.T3 is { ViewOnly: true })
        {
            ShowToast(T3Threads.ViewOnlyNote);
            return false;
        }
        int before = files.Count;
        int skipped = ChatAttach.Add(files, paths);
        if (files.Count > 0) T3.HoldProject(thread);
        if (skipped > 0) ShowToast(ChatAttach.Skipped(skipped));
        ShowFiles();
        input.Focus();
        return files.Count > before;
    }

    private void Unattach(string path)
    {
        files.Remove(path);
        ShowFiles();
    }

    /// The files waiting under the line; on a T3 thread each one it won't take says why on its chip (T3Chats' limits).
    private void ShowFiles()
    {
        Dictionary<string, string>? notes = null;
        if (thread.T3 is not null && files.Count > 0)
        {
            notes = new();
            foreach (var (path, why) in T3Chats.Rejects(files)) notes[path] = T3Chats.RejectNote(why);
        }
        chat.ShowPending(files, Unattach, notes);
        PaintSend();
    }

    /// Words and files into a T3 thread: those T3 doesn't take wait under the line again with why; when none went, the
    /// words wait too.
    private async Task SendT3Files(ChatThread t, string text, List<string> sending)
    {
        chat.Show(t);
        var got = await T3.SendFiles(t, text, sending);
        if (!ReferenceEquals(t, thread))
        {
            KeepRejected(t, got.Sent.How == "no-files" ? text : "", got.Rejected);
            return;
        }
        foreach (var (path, _) in got.Rejected)
            if (!files.Contains(path)) files.Add(path);
        if (got.Sent.How == "no-files")
        {
            if (input.Text.Length == 0) input.Text = text;
            if (got.Rejected.Count > 0) ShowToast(T3Chats.RejectNote(got.Rejected[0].Why));
        }
        else if (got.Rejected.Count > 0) ShowToast(Tr($"파일 {got.Rejected.Count}개는 보내지 못했습니다", $"{got.Rejected.Count} files were not sent"));
        ShowFiles();
        chat.Show(t);
        Header();
        BuildList();
    }

    // ── what the conversations do ───────────────────────────────────────────────────────────────
    /// An answer being streamed tells of every piece it gets: the conversations that changed are followed once per this
    /// many milliseconds (a frame or two), not once per piece.
    private const int FlushEveryMs = 33;

    /// How many marks may outlast their conversations before all are dropped (they are made again as chats change).
    private const int MarksSpare = 16;

    private readonly System.Windows.Threading.DispatcherTimer flush = new(System.Windows.Threading.DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(FlushEveryMs) };
    private readonly List<ChatThread> updated = new();
    private readonly Dictionary<ChatThread, ThreadMark> marks = new();

    /// What the gauge, the composer's chips, the list and the bar show of a conversation, as far as an update can change
    /// it. A streamed piece changes none of it, only the text drawn in the conversation.
    private readonly record struct ThreadMark(int Messages, bool Busy, string Title, string? Group, string Model, string? Effort,
        LocalFastMode? Speed, string Side, bool Tidying, string? Project, string? Session, bool Waits, bool Approval);

    private void OnUpdated(ChatThread t)
    {
        if (t.T3 is not null && !ReferenceEquals(t, thread)) return;
        if (!updated.Contains(t)) updated.Add(t);
        if (!flush.IsEnabled) flush.Start();
    }

    private void Flush()
    {
        flush.Stop();
        var changed = updated.ToArray();
        updated.Clear();
        foreach (var t in changed) Follow(t);
        if (marks.Count > host.Chats.Threads.Count + MarksSpare) marks.Clear();
    }

    /// A conversation that changed: the open one's text is drawn again (ChatView redraws only the message that changed),
    /// and what follows its state (ThreadMark) only when that state is another than last time.
    private void Follow(ChatThread t)
    {
        bool open = ReferenceEquals(t, thread);
        if (open) FollowDetail(update: true);
        if (t.T3 is not null)
        {
            if (!open) return; // another conversation was opened meanwhile
            chat.Update(t);
            PaintComposer();
            if (shownTitle != T3TitleKey(t) || fresh != NewOpen) Header();
            return;
        }
        if (open) chat.Update(t);
        var mark = new ThreadMark(t.Messages.Count, t.Busy, t.Title, t.Group, t.Model, t.Effort, t.FastMode, ChatSides.KeyOf(t),
            host.Chats.IsCompacting(t), t.T3ProjectKey, t.SessionId, Engine.Waits(t), ApprovalShows(t));
        if (marks.TryGetValue(t, out var was) && was == mark) return;
        marks[t] = mark;
        if (open)
        {
            Gauge(); // 정리 is off while it answers
            PaintComposer();
            PaintAccount();
        }
        if (ListChanged()) BuildList();
        if (open && (shownTitle != BloomTitleKey(t) || fresh != NewOpen)) Header();
    }

    private void OnSessions()
    {
        Header();
        BuildList();
    }

    private void OnAccounts()
    {
        if (Dispatcher.HasShutdownStarted) return;
        Dispatcher.BeginInvoke(UsageRead, System.Windows.Threading.DispatcherPriority.Background);
    }

    private void OnCatalog()
    {
        if (Dispatcher.HasShutdownStarted) return;
        Dispatcher.BeginInvoke(() =>
        {
            if (!IsVisible) return;
            picker.Close();
            t3Menu?.RefreshLocal();
            Header();
        }, System.Windows.Threading.DispatcherPriority.Background);
    }

    private void OnTheme()
    {
        accountShown = chipsShown = null;
        detail.InvalidateLook();
        newShown = ""; // its cards' bars have the accent, which is not in what they say
        chrome.Apply();
        DressPage();
        chat.LetGo(); // cards kept while their answer is drawn again are painted for the theme before
        chat.Show(thread);
        ShowFiles();
        waiting.Restyle(); // its tint is a share of the theme's
        Header();
        BuildList();
        PaintRail(true);
        studio?.Repaint();
        handoff?.Dress();
        handoffChips?.Invoke();
    }

    /// Another style: the list's bar again, the list in that style (the window's chrome follows the Theme.Changed a
    /// switch of style raises first).
    private void OnStyle()
    {
        ApplyStyle();
        PlaceCaption();
        BuildList();
    }

    /// The parts the style shapes here: the side's head, the conversation's head, the composer, and the columns they stand
    /// in.
    private void ApplyStyle()
    {
        ApplySideStyle();
        DressPage();
        chat.FadeEdges();
        layout = ChatLayout.For(root.ActualWidth); // each style's reading line is as wide as its own
        ShapeComposer();
        LayPage();
    }

    /// The plane and the sheet on it. Over the glass the plane is the glass itself; the lab's page lies on the window, from
    /// edge to edge. The window's rim is the only line round the sheet, and nothing here is drawn over it: 기본 and 글래스
    /// lay the sheet out to the window's edges, with a line where the side meets it, and Liquid keeps it in from them, with
    /// no line of its own. What lies on it is as far in from the window in every case.
    private void DressPage()
    {
        bool sheet = !labSide, inset = sheet && UiStyle.Liquid, zoomed = WindowState == WindowState.Maximized;
        const double edge = ChatLayout.Edge, line = ChatLayout.EdgeLine;
        SheetPaint.Page(plane, paper, chrome.Glass, sheet);
        SheetPaint.Plane(plane, chrome.Glass, zoomed);
        var (flush, corners) = SheetPaint.Flush(zoomed);
        var room = !sheet ? default : inset ? new Thickness(0, edge, edge, edge) : flush;
        paper.Margin = room;
        paper.Padding = !sheet ? default : new Thickness(line - room.Left, edge + line - room.Top, edge + line - room.Right, edge + line - room.Bottom);
        paper.CornerRadius = !sheet ? default : inset ? Radii.Card : corners;
        paperDivider.BorderBrush = Theme.P.Line;
        paperDivider.CornerRadius = new CornerRadius(corners.TopLeft, 0, 0, corners.BottomLeft);
        paperDivider.Width = corners.TopLeft + line;
        paperDivider.Margin = new Thickness(0, flush.Top, 0, flush.Bottom);
        paperDivider.Visibility = sheet && !inset ? Visibility.Visible : Visibility.Collapsed;
    }

    /// QA: the window's caption (its buttons, the maximize one's hit test).
    internal WindowCaption ChromeForQa => chrome;

    // ── small parts ─────────────────────────────────────────────────────────────────────────────
    /// A button with no fill until hovered (모두 종료): its words, faint.
    private static SmoothBorder GhostButton(string label, Action click)
    {
        var b = new SmoothBorder
        {
            Height = 30,
            Background = Brushes.Transparent,
            Role = () => Radii.Control(30),
            Padding = new Thickness(10, 0, 10, 0),
            Margin = new Thickness(2, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand,
            Child = Theme.Label(label, 13, Theme.P.TextDim, inBorder: true),
        };
        b.MouseEnter += (_, _) => b.Background = Theme.P.Hover;
        b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
        b.MouseLeftButtonUp += (_, e) =>
        {
            click();
            e.Handled = true;
        };
        return b;
    }
}
