using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;
using Bloom.Ai;
using Bloom.App;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// AI 채팅 in a window of its own (taskbar, Alt+Tab, resizable; opened maximized or as last left, ChatWindow.Place):
/// the list on the left (ChatWindow.Sessions: Bloom's chats and T3's threads in one list, the account chip at its foot,
/// ChatWindow.Account), the open conversation on the right under a bar with its name and actions, the composer under it
/// with the model and level chips (ChatWindow.Composer), and beside it the conversation's questions (ChatWindow.Rail).
/// Its widths step with the window's (ChatLayout). The list's switch at the top turns it to 디자인 실험실
/// (ChatWindow.Lab): the sessions by kind, 새 실험, and an experiment's screen with its composer (ChatWindow.LabComposer). The same conversations as the launcher's quick chat (Tab): what is asked there shows here, and
/// either side goes on with it. Files and pictures: the 📎 button or Ctrl+O, dropping them on the window, Ctrl+V.
/// The window draws its own caption on Bloom's glass (DewWindowChrome): the bars over the list and the conversation are
/// the handle to drag it by, with the window buttons at the conversation bar's right end in the default style
/// (WindowButtons) and before the list's name in 이슬 (TrafficLights); a switch of style rebuilds it in place.
internal sealed partial class ChatWindow : Window, IChatHost
{
    private readonly Host host;
    private readonly Grid root = new() { Background = Theme.P.Solid };
    private readonly Grid main = new();
    private readonly DewWindowChrome chrome;
    private readonly ChatView chat;
    private readonly TextBlock title = Theme.T("", 13, Theme.P.Text, Theme.Semi);
    private readonly TextBlock where = Theme.T("", 12, Theme.P.TextFaint, Theme.Regular);
    private readonly ContentControl titleBadge = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel tools = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock toast = Theme.T("", 12.5, Theme.P.Text, Theme.Medium, false);
    private readonly SmoothBorder toastCard;
    private readonly List<string> files = new();
    private ChatThread thread;
    private string shownTitle = "";

    /// The list's width, the reading line's and the rail's for the window's width now (ChatLayout).
    private ChatLayout layout = ChatLayout.Narrow;

    private readonly ColumnDefinition sideColumn = new() { Width = new GridLength(ChatLayout.Narrow.Side) };
    private FrameworkElement composerCard = null!;

    /// The bars over the list and the conversation: the band that drags the window.
    private const double BarHeight = 52;

    /// The conversation's bar: its name, its actions and, in the default style, the window buttons.
    private readonly Grid threadBar = new();

    /// The conversation bar's sides: its name in from the list, its actions in from the window's edge (the default
    /// style's window buttons sit GlassFrame.ButtonsInset in), the window buttons after the actions.
    private const double BarInset = 24, BarEnd = 12, ButtonsGap = 8;

    public ChatWindow(Host host, ChatThread first)
    {
        this.host = host;
        thread = first;
        Title = Tr("Bloom AI 채팅", "Bloom AI Chat");
        Width = 1060;
        Height = 720;
        MinWidth = 780;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        Background = Theme.P.Solid;
        Shots.TrackIcon(this);
        chrome = new DewWindowChrome(this, root, () => BarHeight) { Page = main };

        root.ColumnDefinitions.Add(sideColumn);
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        root.Children.Add(BuildSide());
        var line = new SmoothBorder { Background = Theme.P.Line };
        Grid.SetColumn(line, 1);
        root.Children.Add(line);

        // right: the conversation's bar, the conversation, the composer
        main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(BarHeight) });
        main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1) });
        main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        threadBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        threadBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        threadBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        // Measure the destination first so even a long title leaves the project selector reachable.
        var names = new DockPanel { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, ClipToBounds = true };
        title.VerticalAlignment = where.VerticalAlignment = VerticalAlignment.Center;
        where.Margin = new Thickness(10, 1, 0, 0);
        titleBadge.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(titleBadge, Dock.Right);
        DockPanel.SetDock(where, Dock.Right);
        names.Children.Add(titleBadge);
        names.Children.Add(where);
        names.Children.Add(title);
        threadBar.Children.Add(names);
        Grid.SetColumn(tools, 1);
        threadBar.Children.Add(tools);
        chrome.Buttons.Margin = new Thickness(ButtonsGap, 0, 0, 0);
        Grid.SetColumn(chrome.Buttons, 2);
        threadBar.Children.Add(chrome.Buttons);
        // the bar is the window's caption: its buttons and the thread's badge still take clicks
        WindowChrome.SetIsHitTestVisibleInChrome(tools, true);
        WindowChrome.SetIsHitTestVisibleInChrome(titleBadge, true);
        main.Children.Add(threadBar);
        main.Children.Add(Rule(1));

        chat = new ChatView(host, this) { ReadWidth = layout.Read, NeutralBubbles = true };
        Grid.SetRow(chat, 2);
        main.Children.Add(chat);
        var rail = BuildRail();
        Grid.SetRow(rail, 2);
        main.Children.Add(rail);
        Grid.SetRow(labArea, 2);
        main.Children.Add(labArea);

        composerCard = BuildComposer();
        Grid.SetRow(composerCard, 3);
        main.Children.Add(composerCard);
        var labFoot = BuildLabComposer();
        Grid.SetRow(labFoot, 3);
        main.Children.Add(labFoot);

        toastCard = new SmoothBorder
        {
            Background = Theme.P.Popup,
            BorderBrush = Theme.P.PopupLine,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(14, 7, 14, 8),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 10),
            Child = toast,
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
        };
        Radii.Fit(toastCard, 10); // a long message wraps
        Grid.SetRow(toastCard, 2);
        main.Children.Add(toastCard);
        Grid.SetColumn(main, 2);
        root.Children.Add(main);
        Content = root;
        Theme.Scaled(this, root); // 설정 > 일반 > 크기
        root.SizeChanged += (_, _) => ApplyLayout();
        main.SizeChanged += (_, _) => PaintRail();
        chat.Scrolled += () => PaintRail();

        PreviewKeyDown += OnKey;
        AllowDrop = true;
        DragOver += (_, e) =>
        {
            e.Effects = e.Data.GetDataPresent(ThreadFormat) && !labSide ? DragThread(e, false) : e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };
        DragLeave += (_, _) => Mark(null);
        Drop += (_, e) =>
        {
            if (e.Data.GetDataPresent(ThreadFormat)) DragThread(e, true);
            else if (e.Data.GetData(DataFormats.FileDrop) is string[] paths)
            {
                if (labSide) LabTake(paths);
                else Attach(paths);
            }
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
        chat.EmptyFor = T3Empty;
        chat.OpenHandoff = OpenHandoff;
        Activated += (_, _) =>
        {
            WatchT3();
            if (T3.Present) T3.Forward();
        };
        Deactivated += (_, _) => WatchT3();
        StateChanged += (_, _) => WatchT3();
        IsVisibleChanged += (_, _) => WatchT3();
        GptCatalog.Updated += OnCatalog;
        ClaudeCatalog.Updated += OnCatalog;
        ApiCatalog.Updated += OnCatalog;
        OmpCatalog.Updated += OnCatalog;
        Theme.Changed += OnTheme;
        UiStyle.Changed += OnStyle;
        LabStore.Changed += OnLabChanged;
        Core.Settings.Saved += OnSettingsSaved;
        Core.Settings.Saved += OnT3Settings;
        StateChanged += (_, _) => KeepState();
        Closing += (_, e) =>
        {
            KeepBounds();
            HideWhileLabWorks(e);
        };
        Closed += (_, _) =>
        {
            t3Menu?.Cancel();
            CloseLab();
            LabStore.Changed -= OnLabChanged;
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
        Loaded += (_, _) => input.Focus();
        if (T3.Present) _ = T3.Refresh(projects: true);
        Open(first);
    }

    /// Shows a conversation (from the side list, the launcher or a command) and puts the cursor in the composer; on the
    /// lab side the list turns back to the conversations.
    public void Open(ChatThread t)
    {
        if (labSide) SetSide(false);
        ShowThread(t);
    }

    /// The conversation in the chat side's place, whichever side shows.
    private void ShowThread(ChatThread t, bool removed = false)
    {
        t3Menu?.Cancel();
        if (!ReferenceEquals(thread, t))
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
        PaintAccount();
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
        if (gone.Contains(thread)) ShowThread(host.Chats.Latest ?? host.Chats.New(), removed: true);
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
        if (!AiModels.HasEffort(model)) return;
        Chats.SetEffort(thread, AiModels.Next(AiModels.Efforts(model), Chats.EffortOf(thread)));
        ShowToast(Tr($"생각 수준: {T3ModelMenu.LevelName(Chats.EffortOf(thread))}", $"Thinking effort: {T3ModelMenu.LevelName(Chats.EffortOf(thread))}"));
        host.Chats.PreStart(thread);
        Header();
    }

    public void FocusComposer()
    {
        input.Focus();
        Keyboard.Focus(input);
    }

    public void ShowToast(string text)
    {
        toast.Text = text;
        toast.TextWrapping = TextWrapping.Wrap;
        toastCard.Visibility = Visibility.Visible;
        toastCard.Opacity = 1;
        var fade = Motion.Paced(new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(Motion.Fades ? 220 : 0)) { BeginTime = TimeSpan.FromMilliseconds(Motion.Fades ? 1300 : 1500) });
        fade.Completed += (_, _) =>
        {
            if (toastCard.Opacity == 0) toastCard.Visibility = Visibility.Collapsed;
        };
        toastCard.BeginAnimation(OpacityProperty, fade);
    }

    // ── the conversation's bar: its name, its group, T3에서 이어 하기, 세션 종료, ⋯ ─────────────────
    private void Header()
    {
        PaintChatFrame();
        PaintT3Notice();
        PaintComposer();
        PaintAccount();
        where.Visibility = IsT3Chat ? Visibility.Collapsed : Visibility.Visible;
        if (labSide)
        {
            LabHeader();
            return;
        }
        if (thread.T3 is not null)
        {
            T3Header();
            return;
        }
        string group = host.Chats.GroupOf(thread)?.Name ?? "";
        shownTitle = BloomTitleKey(thread);
        title.Text = NameOf(thread);
        where.Text = group;
        titleBadge.Content = IsT3Chat ? T3Badge(thread) : null;
        tools.Children.Clear();
        if (IsT3Chat && thread is { SessionProvider: "t3", SessionId: { } id })
            tools.Children.Add(OpenT3Button(id));
        else if (!IsT3Chat && thread.Messages.Count > 0 && T3.Present)
        {
            var hand = GhostButton(G.NewWindow, Tr("T3에서 이어 하기", "Continue in T3"), () => StartHandoff());
            hand.ToolTip = Tr("이 대화를 담아 새 T3 스레드를 만듭니다", "Starts a new T3 thread with this chat");
            tools.Children.Add(hand);
        }
        if (host.Chats.IsLive(thread))
        {
            var end = GhostButton(G.Stop, Tr("세션 종료", "End session"), () => EndSession(thread));
            end.ToolTip = Tr("대화 메모리를 해제하고 새 대화를 엽니다. 대화 기록은 유지됩니다.", "Unloads chat memory and opens a new chat. Chat history is kept.");
            tools.Children.Add(end);
        }
        tools.Children.Add(gaugeBox);
        Gauge();
        if (thread.Messages.Count > 0)
            tools.Children.Add(SmallButton(More, Tr("더보기", "More"), b => menu.Open(ThreadActions(thread, b), b)));
    }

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
        if (renaming is { IsKeyboardFocused: true } || handoff is not null) return; // their own Enter and Esc
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0, shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        // an open menu or list takes the keys
        if (t3Menu is { IsOpen: true })
        {
            e.Handled = t3Menu.HandleKey(key, Keyboard.Modifiers);
            return;
        }
        if (menu.HandleKey(key) || picker.HandleKey(key) || accounts.HandleKey(key))
        {
            e.Handled = true;
            return;
        }
        if (SelectKey(key, ctrl))
        {
            e.Handled = true;
            return;
        }
        if (labSide && LabKey(key, ctrl))
        {
            e.Handled = true;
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
            Key.Escape when (thread.T3 is not null ? T3Stops : thread.Busy) => () => host.Chats.Stop(thread),
            Key.N when ctrl && shift && T3.Present => () => Open(T3.Draft()),
            Key.N when ctrl => () => Open(host.Chats.New()),
            Key.O when ctrl => PickFiles,
            Key.F when ctrl => ShowThreads,
            Key.L when ctrl => ShowThreads,
            Key.M when ctrl && shift => SwitchProvider,
            Key.M when ctrl => PickModel,
            Key.E when ctrl => CycleEffort,
            Key.W when ctrl => Close,
            _ => null,
        };
        if (run is null) return;
        run();
        e.Handled = true;
    }

    // ── attachments ─────────────────────────────────────────────────────────────────────────────
    private void Attach(IEnumerable<string> paths)
    {
        if (thread.T3 is { ViewOnly: true })
        {
            ShowToast(T3Threads.ViewOnlyNote);
            return;
        }
        int skipped = ChatAttach.Add(files, paths);
        if (files.Count > 0) T3.HoldProject(thread);
        if (skipped > 0) ShowToast(ChatAttach.Skipped(skipped));
        ShowFiles();
        input.Focus();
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
        bool Tidying, string? Project, string? Session);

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
        if (t.T3 is not null)
        {
            if (!open) return; // another conversation was opened meanwhile
            chat.Update(t);
            PaintComposer();
            if (shownTitle != T3TitleKey(t)) Header();
            return;
        }
        if (open) chat.Update(t);
        var mark = new ThreadMark(t.Messages.Count, t.Busy, t.Title, t.Group, t.Model, t.Effort, host.Chats.IsCompacting(t),
            t.T3ProjectKey, t.SessionId);
        if (marks.TryGetValue(t, out var was) && was == mark) return;
        marks[t] = mark;
        if (open)
        {
            Gauge(); // 정리 is off while it answers
            PaintComposer();
        }
        if (ListChanged()) BuildList();
        if (open && shownTitle != BloomTitleKey(t)) Header();
    }

    private void OnSessions()
    {
        Header();
        BuildList();
    }

    private void OnAccounts()
    {
        if (Dispatcher.HasShutdownStarted) return;
        Dispatcher.BeginInvoke(PaintAccount, System.Windows.Threading.DispatcherPriority.Background);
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
        chrome.Apply();
        chat.Show(thread);
        Header();
        BuildList();
        PaintRail(true);
        PaintLabComposer();
    }

    /// Another style: the list's bar again, the list in that style (the window's chrome follows the Theme.Changed a
    /// switch of style raises first).
    private void OnStyle()
    {
        ApplyStyle();
        BuildList();
    }

    /// The parts the style shapes here: the list's bar (이슬's window buttons before its name), the conversation bar's
    /// right end (the default style's window buttons at the window's edge).
    private void ApplyStyle()
    {
        bool dew = UiStyle.Dew;
        sideHead.Margin = new Thickness(dew ? DewHeadInset : 16, 0, 8, 0);
        threadBar.Margin = new Thickness(BarInset, 0, dew ? BarEnd : GlassFrame.ButtonsInset, 0);
    }

    /// QA: the window's caption (its buttons, the green one's hit test).
    internal DewWindowChrome ChromeForQa => chrome;

    // ── small parts ─────────────────────────────────────────────────────────────────────────────
    private static SmoothBorder Rule(int row)
    {
        var line = new SmoothBorder { Background = Theme.P.Line };
        Grid.SetRow(line, row);
        return line;
    }

    /// A button with no fill until hovered (T3에서 이어 하기, 세션 종료, 모두 종료): a glyph and its words, faint.
    private static SmoothBorder GhostButton(char? glyph, string label, Action click, double maxText = double.PositiveInfinity)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        if (glyph is { } c)
        {
            var g = Theme.Glyph(c, 12, Theme.P.TextDim);
            g.VerticalAlignment = VerticalAlignment.Center;
            g.Margin = new Thickness(0, 1, 7, 0);
            sp.Children.Add(g);
        }
        var words = Theme.T(label, 12, Theme.P.TextDim, Theme.Regular, double.IsFinite(maxText));
        words.MaxWidth = maxText;
        sp.Children.Add(words);
        var b = new SmoothBorder
        {
            Height = 28,
            Background = Brushes.Transparent,
            Role = () => Radii.Control(8, 28),
            Padding = new Thickness(10, 0, 10, 0),
            Margin = new Thickness(2, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand,
            Child = sp,
        };
        sp.VerticalAlignment = VerticalAlignment.Center;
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
