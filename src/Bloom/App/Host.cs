using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Native;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

internal sealed partial class Host
{
    public readonly Options Opt;
    internal readonly ForegroundWork Ahead = new(Win32.AboveNormal);
    public AppIndex Apps = null!;
    public EverythingClient Everything = null!;
    public Clip.ClipboardHistory Clipboard = null!;
    public readonly Processes Processes = new();
    public Hotkeys Shortcuts = null!;
    public Ocr.OcrOutput? LastOcr;
    private bool ocrBusy;
    private DispatcherTimer? procTick;
    public Chats Chats = null!;
    public App.Mcp.McpServer Mcp = null!;
    public Engine Engine = null!;
    public Launcher Window = null!;
    public ToolDock Tools = null!;
    private SettingsWindow? settingsWindow;
    private OnboardingWindow? tour; // the tutorial window while it is open
    private ChatWindow? chatWindow;

    /// The AI 채팅 window while it shows (else zero): what a tool the AI brings up floats beside.
    public IntPtr ChatWindowHandle => chatWindow is { IsVisible: true } c ? new System.Windows.Interop.WindowInteropHelper(c).Handle : IntPtr.Zero;
    private WinKeyHook? winKey;
    private ElevatedWinKey? winKeyAdmin;
    private bool winKeyOffered; // the reinstall of a helper of another protocol was offered this run
    private StallWatch? stalls;
    private Tray? tray;
    private Dispatcher ui = null!;
    private DispatcherTimer? dataTick;
    private DispatcherTimer? alarmTick;
    private DispatcherTimer? ecoDelay;
    private long ecoEpoch;
    private bool colorBusy;
    private int dataQueued;

    public Host(Options opt) => Opt = opt;

    // Listen first: even a damaged settings file read before WPF starts must get its notice.
    internal Task<Settings> ReadSettings()
    {
        ui = Dispatcher.CurrentDispatcher;
        if (!Opt.Demo && Opt.CaptureDir is null) StoreIssue.Found += ShowStoreIssue;
        return Task.Run(Settings.Read);
    }

    public void Start(Settings firstSettings)
    {
        Demo.On = Opt.Demo || Opt.ResponsiveRounds is not null; // before anything reads the PC
        if (Opt.Lang is { } lang) Lang.Init(lang); // before the settings, which would fix it otherwise
        if (Opt.NotesFrom is { } notes && Paths.IsDev) ReleaseNotes.Base = notes.EndsWith('/') ? notes : notes + "/";
        Settings.Load(firstSettings);
        // started at sign-in: the taskbar add-on goes first, before the indexing, the home and the usage lookups, so the
        // stock taskbar shows as briefly as it can
        if (Opt.Autostart) Addons.AddonHub.Begin(autostart: true);
        foreach (var store in DataStores.AfterSettings) store.Load?.Invoke();
        if (!Settings.Current.GpuDrawing) // 설정 › 일반
        {
            System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
            Native.WpfGpu.LeaveOut();
        }
        Theme.InitScale();
        ScrollGlide.Listen();
        Theme.Apply(Settings.Current.Theme);
        Native.SystemEffects.Watch(Theme.SystemChanged); // 투명 효과, high contrast, a remote desktop, energy saver
        Theme.Changed += () => Addons.AddonHub.FollowTheme(Theme.P.Dark); // every add-on's light or dark
        VisibleWindows.Start(); // before the first window: the stall watch and efficiency mode follow what shows

        Apps = new AppIndex();
        MakeEverything();
        Chats = new Chats(ui) { PreStartOn = Opt.CaptureDir is null && !Opt.Demo }; // QA pictures and the demo never start a CLI
        var tools = new App.Mcp.BloomTools(this, ui);
        Mcp = new App.Mcp.McpServer(tools);
        WireChatTools(tools);
        Engine = new Engine(this);
        Clipboard = new Clip.ClipboardHistory(ui);
        Icons.Start(ui);
        Window = new Launcher(this) { Capturing = Opt.CaptureDir is not null };
        Music.MusicPlayer.Session = new(Window);
        Tools = new ToolDock(this);
        // a site's icon arrived, or the bookmarks' icons were read: the rows showing them take them in place (a hidden
        // launcher builds anew when it opens)
        void TakeSiteIcons() => ui.BeginInvoke(() =>
        {
            if (Window.IsShowing) Window.TakeSiteIcons();
        });
        Browser.Favicons.Fetched += TakeSiteIcons;
        Browser.BookmarkIcons.Changed += TakeSiteIcons;
        // read once on a worker, so the first search has them; asked once the start has settled, not during it
        if (Features.On("bookmarks")) ui.BeginInvoke(DispatcherPriority.ApplicationIdle, () => Browser.Bookmarks.All());
        ui.BeginInvoke(DispatcherPriority.ApplicationIdle, WordInkHold.Start);
        if (StartBench()) return;
        var initialCatalog = Demo.On ? null : GptCatalog.RefreshAsync();
        ClaudeCatalog.Start(); // the saved Claude model lists; an account is asked when its list is first wanted (none in demo mode)
        if (!Demo.On && OmpCli.FindCli() is not null && (Settings.Current.AiProvider == "omp" || Settings.Current.TranslateProvider == "omp" || Settings.Current.OmpModels.Count > 0)) OmpCatalog.Ensure(); // `omp models`, once in 3 days
        _ = CodexAppHome.Sweep(); // a sign-in link a crash left in Bloom's Codex folders
        _ = Task.Run(() => Browser.ImageSearch.Sweep(LensDir, TimeSpan.Zero)); // 구글 이미지 검색 pages a quit left
        if (StartQaRun()) return;

        if (Opt.Demo) BeginDemo();
        WireRefresh();

        Apps.Start();
        if (Opt.CaptureDir is null)
        {
            StartLive();
            MemoryTrim.AfterStart(() => initialCatalog is { IsCompleted: false } || AiUsage.Busy);
        }
        else _ = Captures.Run(this, Opt.CaptureDir);
        Log.Write($"started {(Paths.IsDev ? "dev " + Paths.Data : "")} pid {Environment.ProcessId}");
    }

    /// What the chats get from Bloom: its MCP server and the asking in a conversation.
    private void WireChatTools(App.Mcp.BloomTools tools)
    {
        // Bloom's MCP server for the chats (설정 > PC 작업 · MCP): Claude Code asks the user itself; for Codex runs the
        // server asks in the chat (Approve)
        ClaudeSession.PcTools = () =>
        {
            if (!App.Mcp.BloomTools.OfferedTo("claude")) return null;
            Mcp.Start();
            return (Mcp.Server, App.Mcp.BloomTools.Doing);
        };
        ClaudeSession.PrepareMcp = McpCatalog.PreparePicked;
        CodexSession.PrepareMcp = McpCatalog.PreparePicked;
        CodexSession.Relay = () =>
        {
            Mcp.Start();
            return (App.Mcp.McpServer.Command, Mcp.Pipe);
        };
        CodexSession.PcTools = () =>
        {
            if (!App.Mcp.BloomTools.OfferedTo("chatgpt")) return null;
            Mcp.Start();
            return (App.Mcp.McpServer.Command, Mcp.Pipe, tools.Hint);
        };
        // omp chats: the same server, started per conversation from its .omp/mcp.json (Ai\OmpMcp.cs); Bloom asks in the chat
        OmpSession.PrepareMcp = McpCatalog.PreparePicked;
        OmpSession.Relay = CodexSession.Relay;
        OmpSession.PcTools = () =>
        {
            if (!App.Mcp.BloomTools.OfferedTo("omp")) return null;
            Mcp.Start();
            return (App.Mcp.McpServer.Command, Mcp.Pipe);
        };
        tools.Approve = (conversation, tool, input) => ui.InvokeAsync(() => Chats.AskInConversation(conversation, tool, input)).Task.Unwrap();
        Chats.Tools = tools;
    }

    /// A bench run (the responsiveness probe, the documents bench) takes the start here. True: it did.
    private bool StartBench()
    {
        if (Opt.ResponsiveRounds is { } responsive)
        {
            _ = ResponsivenessBench.Run(this, ui, responsive);
            return true; // synthetic sources only: no watchers, clipboard listeners, provider polling or global hooks
        }
        if (Opt.MdBenchFile is { } mdBench)
        {
            _ = MdBench.Run(this, mdBench, Opt.MdBenchIn, Opt.MdBenchRounds);
            return true; // documents only, as the responsiveness probe
        }
        return false;
    }

    /// A QA run of one view (a chat, the warm-up bench, Space Cleaner, OCR, paste, glass) takes the start here. True:
    /// it did.
    private bool StartQaRun()
    {
        if (Opt.ChatFile is not null)
        {
            _ = Captures.Chat(this, Opt.ChatFile, Opt.QaModel ?? "haiku", Opt.QaEffort, Opt.QaAsk?.Split('|'));
            return true;
        }
        if (Opt.WarmFile is not null)
        {
            _ = WarmBench.Run(this, Opt.WarmFile, Opt.QaModel, Opt.QaEffort);
            return true;
        }
        if (Opt.SpaceDir is not null)
        {
            _ = Captures.Space(this, Opt.SpaceDir, Opt.SpacePath ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            return true;
        }
        if (Opt.LensQa is [var lensDir, .. var lensPngs])
        {
            _ = Captures.LensQa(this, lensDir, lensPngs);
            return true;
        }
        if (Opt.OcrFile is not null)
        {
            _ = Opt.OcrSheet is [var png, var truth] ? Captures.OcrBench(this, png, truth, Opt.OcrFile) : Captures.OcrTest(this, Opt.OcrFile, Opt.QaTranslate);
            return true;
        }
        if (Opt is { LiveDir: { } liveDir, LiveRect: [var lx, var ly, var lw, var lh] })
        {
            _ = Captures.LiveTranslate(this, new Ocr.ScreenRect(lx, ly, lw, lh), liveDir, Opt.LiveSeconds);
            return true;
        }
        if (Opt.PickDir is { } pickDir)
        {
            _ = Captures.PickLive(this, pickDir);
            return true;
        }
        if (Opt.PasteFile is not null)
        {
            _ = Captures.Paste(this, Opt.PasteFile, Opt.Display ?? 2);
            return true;
        }
        if (Opt.GlassFile is not null)
        {
            Apps.Start();
            Window.Capturing = false;
            _ = Captures.Glass(this, Opt.GlassFile, Opt.Display ?? 2);
            return true;
        }
        if (Opt.ChromeDir is not null)
        {
            Window.Capturing = false;
            _ = Captures.Chrome(this, Opt.ChromeDir, Opt.Display ?? 2);
            return true;
        }
        return false;
    }

    /// What the lists show changed: the events that ask for a refresh, and the timer that makes a burst of them one.
    private void WireRefresh()
    {
        Chats.Updated += t => Window.ChatChanged(t);
        Chats.SessionsChanged += () => Window.SessionsChanged();
        // a tool call waiting while no Bloom window is in front: a card says so
        Notices.OpenUpdates = () => OpenSettings("about"); // its first line is the version and the update
        Notices.UpdateNow = UpdateNow;
        Chats.AskWaiting += (thread, ask) =>
        {
            if (!Window.IsActive && chatWindow?.IsActive != true) Notices.Ask(ask.Says, () => OpenChat(thread));
        };
        Rates.Updated += () => Later();
        RecentFiles.Updated += Later;
        OpenWindows.Updated += Later;
        Clipboard.Changed += () => Later();
        CalcHistory.Changed += Later;
        Quicklinks.Changed += () => Later();
        UserCommands.Changed += () => Later();
        NoticeLog.Changed += () => Later();
        Notices.ActiveChanged += () =>
        {
            if (Window.IsShowing && Home.HasOnPage("aiwork")) Later();
        };
        Chats.T3.HomeChanged += () =>
        {
            if (Window.IsShowing && Home.HasOnPage("t3projects", expandedOnly: true)) Later();
        };
        Apps.Changed += () => ui.BeginInvoke(() =>
        {
            if (Quitting) return;
            if (Apps.MoveKept()) ApplyHotkeys();
            Later();
        });
        Timers.Changed += () => ui.BeginInvoke(Window.DataChanged); // seldom, and mostly a press on one that shows: drawn with it
        Timers.Changed += SyncAlarm;
        AiUsage.Updated += Later;
        AiUsage.Updated += UsageExport.Changed;
        TokenStats.Updated += Later;
        Notes.Changed += _ => { if (Home.HasOnPage("notes")) Later(); }; // a note written, pinned or gone
        // bursts of change events become one refresh, 300 ms after the first; the timer sleeps in between
        dataTick = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromMilliseconds(300) };
        dataTick.Tick += (_, _) =>
        {
            dataTick.Stop();
            Interlocked.Exchange(ref dataQueued, 0);
            Window.DataChanged();
        };
    }

    /// An ordinary run (no QA pictures): the alarms, watchers and links, keys, tray, add-ons and updates, then what
    /// the start opens.
    private void StartLive()
    {
        // timers and reminders: due ones ring (also those that came due while Bloom was off), the countdowns tick
        alarmTick = new DispatcherTimer(DispatcherPriority.Normal, ui);
        alarmTick.Tick += (_, _) =>
        {
            foreach (var e in Timers.TakeDue()) Ring(e);
            if (Window.IsShowing) Window.TickLive();
            else SyncAlarm(); // a long wait, or the timer fired a little early
        };
        SystemEffects.ClockChanged += SyncAlarm;
        SystemEffects.ClockChanged += AskShortcutsAgain;
        SyncAlarm();
        Optional("usage", () => AiUsage.Start(ui));
        if (!Opt.Demo) Optional("token stats", () => TokenStats.Start(ui)); // recording mode: made-up numbers (BeginDemo), no log read
        Notices.Quiet = Opt.MeasureSeconds is not null || Opt.SummonRounds is not null;
        if (!Opt.Demo) Optional("notices", () => Notices.Start(ui)); // recording mode: no cards from the real Claude Code and Codex
        if (!Opt.Demo) Optional("schedule", StartSchedule); // 내 AI 명령's own runs
        if (!Opt.Demo) Optional("approvals", () => ClaudeApprovals.Start(ui));
        if (!Opt.Demo) Optional("run card", () => RunCardLink.Start(ui)); // the Run Card add-on's cards: turns and approval requests
        if (!Opt.Demo) Optional("t3 link", T3Link.Start); // the other add-ons' 보내기 · 정지 for T3 Code's threads (PillTaskbar)
        if (!Opt.Demo) Optional("toasts", () => WindowsToasts.Apply(ui));
        if (Opt.MeasureSeconds is { } measure) MeasureLater(measure);
        if (Opt.SummonRounds is { } rounds)
            _ = Opt.Demo ? LauncherFrameBench.Run(this, rounds) : SummonBench.Run(this, rounds);
        if (!Opt.Demo) Optional("clipboard", Clipboard.Start); // recording mode: the PC's clipboard stays out, the samples stay in
        Shortcuts = new Hotkeys();
        Optional("hotkeys", ApplyHotkeys); // a shortcut Windows can't take (a settings file edited by hand) leaves the rest running
        if (!Opt.NoTray)
        {
            tray = new Tray();
            tray.Toggle += Summon;
            tray.OpenSettings += OpenSettings;
            tray.Quit += () => QuitForGood();
        }
        // settings.json was there but could not be read: this run has the defaults, which must not rewrite the Run
        // entry, the logon task or the .md association the user's own settings decided
        bool settingsUnread = Json.IsBlocked(Paths.In("settings.json"));
        if (Settings.Current.Autostart && !Paths.IsDev && !settingsUnread) RepairAutostart();
        if (!Opt.Autostart) Optional("add-ons", () => Addons.AddonHub.Begin(autostart: false));
        Optional("status cell", () => Addons.StatusCell.Start(PressStatusCell, () => Tools.Open("player"))); // the taskbar's network, sound and battery cell, and its song
        if (!settingsUnread) Optional("logon task", LogonTask.SyncLater);
        if (!settingsUnread) RepairFileAssoc(); // Explorer's 연결 프로그램 for .md: this exe (an install moved, settings brought in)
        if (!Opt.Demo) Optional("updates", () => Updates.Start(ui));
        if (!Opt.Demo) Optional("backup", AutoBackup.Start);
        Optional("everything", StartEverything); // 내장 Everything, when the user's own isn't running
        if (!Opt.Demo) ui.BeginInvoke(DispatcherPriority.ApplicationIdle, () => WindowsSettings.Load(Later)); // Windows' own list of its settings, for the search
        // UI-thread stalls go to the log with the windows that showed; watched once start-up has settled, while a window shows
        ui.BeginInvoke(DispatcherPriority.ApplicationIdle, () => stalls = new StallWatch(ui, line => Log.Write($"{line} · {VisibleWindows.Names}"), VisibleWindows.Any));
        WireEco();
        _ = System.Threading.Tasks.Task.Run(() => StallWatch.RemoveOldDumps(System.IO.Path.Combine(Paths.Local, "stalls")));
        Optional("prewarm", Window.Prewarm);
        Optional("home player", () => HomePlayer.Start(Window, Later, Opt.Demo)); // after Prewarm: its moment shown off-screen is nothing to watch for
        Optional("tools", Tools.Restore); // floating tool windows come back now, attached ones with the launcher
        // the board MCP (설정 › 기능 › 보드) once the start has settled: a pipe waiting, no board read and no window
        if (!Opt.Demo) ui.BeginInvoke(DispatcherPriority.ApplicationIdle, () => Optional("board mcp", SyncBoardMcp));
        // started by Explorer's 연결 프로그램: the document (or the song) only — no launcher, and the first-run screens wait for the next start
        if (Opt.Open is { } doc && !OpenHanded(doc)) ui.BeginInvoke(() => DocHandoff.Tell(doc, DocHandoff.Refused)); // never silently
        // started with a board share link: its board only, as a document is
        if (Opt.BoardLink is { } link && !OpenBoardLink(link)) ui.BeginInvoke(() => BoardLinkHandoff.Tell(BoardLinkHandoff.Refused));
        bool handed = Opt.Open is not null || Opt.BoardLink is not null;
        var s = Settings.Current;
        (startRun, startEnv) = StartQueue.Tutorial(handed, Opt.Tour, s.Onboarded, s.TutorialSeen, () => TutorialEnv.Now);
        // before the tutorial opens: it reads whether this settings file had been through the first run
        bool updated = !Opt.Demo && Opt.MeasureSeconds is null && Opt.SummonRounds is null && ReleaseNotes.JustUpdated();
        startQueue = new(StartQueue.Plan(handed, startRun.Count > 0, updated, Opt.Settings, Opt.Show));
        Next();
        if (!handed && startLast is null && !Opt.Demo) _ = Window.PrepareFirstHome();
    }

    /// What shows and what runs decide the stall watch and efficiency mode (EcoMode): checked again when the first
    /// window shows or the last one hides, a chat changes, Bloom's own song starts or stops, and a recording ends.
    private void WireEco()
    {
        VisibleWindows.Changed += shown =>
        {
            stalls?.Watching(shown);
            SyncEco();
        };
        Chats.Updated += _ => SyncEco();
        Music.MusicPlayer.Changed += SyncEco;
        SyncEco();
    }

    private bool IsTimedBusy() => IsRecording || (Music.MusicPlayer.IsPlaying && !Music.MusicPlayer.External) || Chats.Threads.Exists(t => t.Busy);

    /// Efficiency mode while no window shows, no recording is open, Bloom's own song isn't playing and no chat answers.
    /// Turning off is immediate; turning on waits briefly so dismissing the launcher to open Settings/Chat/Lens never
    /// starts the next view throttled.
    private void SyncEco()
    {
        if (!ui.CheckAccess())
        {
            ui.BeginInvoke(SyncEco);
            return;
        }
        if (Quitting || VisibleWindows.Any || IsTimedBusy())
        {
            ecoDelay?.Stop();
            EcoMode.Off();
            return;
        }
        if (EcoMode.IsOn) return;
        ecoEpoch = EcoMode.Epoch;
        if (ecoDelay is null)
        {
            ecoDelay = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromMilliseconds(1500) };
            ecoDelay.Tick += (_, _) =>
            {
                ecoDelay.Stop();
                if (!Quitting && !VisibleWindows.Any && !IsTimedBusy() && EcoMode.Epoch == ecoEpoch) EcoMode.Set(true);
            };
        }
        if (!ecoDelay.IsEnabled) ecoDelay.Start();
    }

    /// The Run entry read on a worker (the start's UI thread has enough to do); written, when it must be, back here.
    private async void RepairAutostart()
    {
        try
        {
            if (!await Task.Run(Autostart.IsCurrent) && Settings.Current.Autostart) Autostart.Set(true);
        }
        catch (Exception e)
        {
            Log.Error("start autostart", e);
        }
    }

    /// Explorer's 연결 프로그램 for .md read on a worker (a dozen registry keys); written, when it must be, back here with
    /// the switch as it is then.
    private async void RepairFileAssoc()
    {
        try
        {
            if (await Task.Run(() => FileAssoc.Stale(Features.On("docs")))) FileAssoc.Repair();
        }
        catch (Exception e)
        {
            Log.Error("start file association", e);
        }
    }

    /// A start step Bloom works without: what it throws is logged and the start goes on, so the keys, the tray and what
    /// the start opens still come (a failure of those ends the start: Program tells the user and quits).
    private static void Optional(string what, Action step)
    {
        try
        {
            step();
        }
        catch (Exception e)
        {
            Log.Error("start " + what, e);
        }
    }

    // ---- what a start opens (StartQueue): each item gets Next as what follows it
    private Queue<StartQueue.Item>? startQueue;
    private StartQueue.Item? startLast;
    private TutorialEnv? startEnv;
    private List<string> startRun = [];

    /// The start's next window. The tutorial and what's-new go on when their window has closed; the launcher and
    /// settings go on at once (settings are last whenever a tutorial is in the plan).
    private void Next()
    {
        if (Quitting || startQueue is not { Count: > 0 } q) return; // a window closed by the quit opens nothing after it
        var item = q.Dequeue();
        var last = startLast;
        startLast = item;
        switch (item)
        {
            case StartQueue.Item.Launcher:
                Summon();
                Next();
                break;
            case StartQueue.Item.Tutorial:
                ShowOnboarding(startRun, Next, startEnv);
                break;
            case StartQueue.Item.WhatsNew when last == StartQueue.Item.Tutorial:
                // the user has just closed the tutorial: the notes follow it at once, in front
                ReleaseNotes.Seen();
                _ = WhatsNew(own: true, focus: true, Next);
                break;
            case StartQueue.Item.WhatsNew:
                // the first start on a new version: 바뀐 점 a moment later, without taking the focus
                ReleaseNotes.Seen();
                var soon = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromSeconds(3) };
                soon.Tick += (_, _) =>
                {
                    soon.Stop();
                    _ = WhatsNew(own: true, focus: false, Next);
                };
                soon.Start();
                break;
            case StartQueue.Item.Settings:
                OpenSettingsAt(Opt.SettingsPage);
                Next();
                break;
        }
    }

    /// 바뀐 점: the version list from GitHub, at this version's notes (설정 › 정보, and once after an update with `quiet`:
    /// no focus, and nothing when the notes can't be had). One window: asked again, the open one comes forward.
    public void ShowWhatsNew(bool quiet = false) => _ = WhatsNew(own: quiet, focus: !quiet, then: null);

    private WhatsNewWindow? whatsNew;
    private bool whatsNewComing; // the changelog is on its way
    private Action? whatsNewThen; // what waits for the window to close (the start's next window)

    /// `own` = Bloom opens it by itself: nothing when this version's notes can't be had. `focus` = it takes the focus.
    /// `then` runs once, when the window closes or when nothing is shown; while a window is open or on its way, it waits
    /// for that one.
    private async Task WhatsNew(bool own, bool focus, Action? then)
    {
        whatsNewThen += then;
        if (whatsNew is not null)
        {
            if (focus) Unattended.Activate(whatsNew);
            return;
        }
        if (whatsNewComing) return;
        whatsNewComing = true;
        string v = ReleaseNotes.Current;
        var versions = await ReleaseNotes.Versions();
        // on its own only with this version's notes at hand (fetched now; the window then has them at once)
        bool skip = own && (versions?.Contains(v) != true || await ReleaseNotes.For(v) is null);
        whatsNewComing = false;
        if (whatsNew is not null) return;
        if (skip)
        {
            WhatsNewDone();
            return;
        }
        whatsNew = new WhatsNewWindow(v, versions, page => OpenSettings(page)) { ShowActivated = focus };
        whatsNew.Closed += (_, _) =>
        {
            whatsNew = null;
            WhatsNewDone();
        };
        whatsNew.Show();
    }

    private void WhatsNewDone()
    {
        var then = whatsNewThen;
        whatsNewThen = null;
        then?.Invoke();
    }

    /// QA (`--qa-measure <s>`): how much memory (and CPU time) this run holds after `seconds` of ordinary running, then
    /// again after the idle trim (MemoryTrim) → memory.txt in the data folder, then quit. Private bytes is the number to
    /// compare (the working set is trimmed while hidden).
    private void MeasureLater(int seconds)
    {
        var wait = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromSeconds(seconds) };
        wait.Tick += (_, _) =>
        {
            wait.Stop();
            static string Line()
            {
                using var me = System.Diagnostics.Process.GetCurrentProcess();
                return $"private {me.PrivateMemorySize64 / 1048576.0:0.0} MB · working set {me.WorkingSet64 / 1048576.0:0.0} MB · managed {GC.GetTotalMemory(false) / 1048576.0:0.0} MB (allocated since start {GC.GetTotalAllocatedBytes() / 1048576.0:0} MB, {GC.CollectionCount(0)} GCs) · cpu {me.TotalProcessorTime.TotalSeconds:0.00} s";
            }
            string before = Line();
            MemoryTrim.Now(); // explicit diagnostic collection; routine idle cleanup does not force GC
            System.IO.File.WriteAllText(Paths.In("memory.txt"), before + "\n" + "after trim: " + Line() + "\n");
            Quit();
        };
        wait.Start();
    }

    /// Something the lists show changed (any thread). Hidden lists are built anew on opening.
    private void Later()
    {
        if (Interlocked.Exchange(ref dataQueued, 1) != 0) return;
        ui.BeginInvoke(() =>
        {
            if (Window.IsShowing) dataTick?.Start();
            else Interlocked.Exchange(ref dataQueued, 0);
        });
    }

    /// While hidden, wait for the first deadline. Recalculate on a clock change or resume, too:
    /// the dispatcher's relative wait need not include the time the PC spent asleep.
    internal void SyncAlarm()
    {
        if (alarmTick is null) return;
        var next = Timers.Current.NextTick(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), Window.IsShowing, Window.Mode == Mode.Timers);
        if (next is not { } wait)
        {
            alarmTick.Stop();
            return;
        }
        if (Window.IsShowing && alarmTick.IsEnabled && alarmTick.Interval == wait) return;
        alarmTick.Interval = wait;
        alarmTick.Start();
    }

    /// A Bloom-only app name changed: names and order again, the list follows.
    public void AppsChanged() => Apps.ApplyNames();

    /// The launcher in front; nothing while a start that failed early never made it (Program's signals come in first).
    public void Summon()
    {
        if (Window is null) return;
        EcoMode.Off();
        Window.Summon(Opt.Display);
        ui.BeginInvoke(DispatcherPriority.Background, SyncEverything); // the user's Everything may have started or ended meanwhile
        ui.BeginInvoke(DispatcherPriority.Background, AskShortcutsAgain);
    }

    /// Opens the hidden launcher straight into a view (no home built first); Chat = the caller shows the conversation.
    private void SummonInto(Mode mode, string text = "")
    {
        EcoMode.Off();
        Window.Summon(Opt.Display, mode, text);
    }

    private int summonQueued; // 1 while a key's Summon waits for the UI thread

    /// A key's own Summon (hook thread or hotkey): the key is marked for SummonTrace, efficiency mode ends and Bloom goes
    /// ahead of the PC's ordinary work on this thread already (a busy PC would hold up the UI thread before it got to
    /// either), the opening runs on the UI thread. A tap while one still
    /// waits for a busy UI thread is dropped: queued too, the second would close the launcher the first had just opened.
    internal void SummonByKey()
    {
        if (Window is null || Interlocked.Exchange(ref summonQueued, 1) == 1) return;
        SummonTrace.Key();
        EcoMode.Off();
        Ahead.Launcher(true);
        ui.BeginInvoke(() =>
        {
            Volatile.Write(ref summonQueued, 0);
            Summon();
        });
    }

    // ── hotkeys ─────────────────────────────────────────────────────────────────────────────────
    internal bool WinKeyActive => winKey?.Active == true;
    public string AltSpaceStatus => Shortcuts?.Status("altspace") ?? "off";

    /// When the launcher opens and when the PC wakes or is unlocked: the app that had one of them may have ended.
    private void AskShortcutsAgain() => Shortcuts?.AskAgain();

    public void ApplyHotkeys()
    {
        if (Opt.CaptureDir is not null) return;
        var s = Settings.Current;
        static string F(string feature, string keys) => Features.On(feature) ? keys : "off"; // 설정 > 기능 lets go of an off feature's keys
        Clipboard.Apply();
        Shortcuts?.Clear();
        Shortcuts?.Set("altspace", s.AltSpace ? "alt+space" : "off", SummonByKey);
        Shortcuts?.Set("open", s.OpenHotkey, SummonByKey);
        Shortcuts?.Set("clipboard", s.ClipHistory ? s.ClipHotkey : "off", () => ToggleClipTab(Launcher.ClipHistoryTab));
        Shortcuts?.Set("snippets", s.SnippetHotkey, () => ToggleClipTab(Launcher.ClipSnippetsTab)); // snippets need no history
        Shortcuts?.Set("color", F("color", s.ColorHotkey), StartColor);
        Shortcuts?.Set("lens", F("lens", s.LensHotkey), () => StartLens("menu"));
        Shortcuts?.Set("ask", F("lens", s.AskHotkey), () => StartLens("ask"));
        Shortcuts?.Set("ocr", F("lens", s.OcrHotkey), () => StartLens("text"));
        Shortcuts?.Set("translate", F("lens", s.TranslateHotkey), () => StartLens("translate"));
        Shortcuts?.Set("live", F("lens", s.LiveHotkey), () => StartLens("live"));
        Shortcuts?.Set("capture", F("lens", s.CaptureHotkey), () => StartLens("capture"));
        Shortcuts?.Set("record", F("lens", s.RecordHotkey), () => StartLens("record"));
        Shortcuts?.Set("windows", F("windows", s.WindowsHotkey), () =>
        {
            OpenWindows.Invalidate();
            ToggleView(Mode.Windows);
        });
        Shortcuts?.Set("emoji", F("emoji", s.EmojiHotkey), () => ToggleView(Mode.Emoji));
        Shortcuts?.Set("quick", F("quick", s.QuickHotkey), () => StartQuick(true));
        Shortcuts?.Set("chat", F("chat", s.ChatHotkey), () => ui.BeginInvoke(ToggleChatWindow));
        Shortcuts?.Set("board", F("board", s.BoardHotkey), () => ui.BeginInvoke(OpenRecentBoard));
        // shortcuts given to single items (Ctrl+K › 단축키 지정), after Bloom's own, which win a clash
        foreach (var k in ItemKeys.All)
        {
            var entry = k.Item;
            Shortcuts?.Set("item:" + entry.Id, Features.Shows(entry.Id) ? k.Combo : "off", () => ui.BeginInvoke(() => RunItemKey(entry)));
        }
        bool wantHook = Settings.Current.WinKey && !Opt.NoHook;
        if (wantHook && winKey is null)
        {
            winKey = new WinKeyHook(SummonByKey);
            winKey.Start();
        }
        else if (!wantHook && winKey is not null)
        {
            winKey.Dispose();
            winKey = null;
        }
        // over apps run as administrator: the elevated helper beside the hook, never instead of it
        bool wantAdmin = wantHook && Settings.Current.WinKeyAdmin && ElevatedWinKey.Offered;
        if (wantAdmin && winKeyAdmin is null) StartWinKeyAdmin();
        else if (!wantAdmin && winKeyAdmin is not null)
        {
            winKeyAdmin.Dispose();
            winKeyAdmin = null;
        }
    }

    private void StartWinKeyAdmin()
    {
        switch (ElevatedWinKey.Check())
        {
            case ElevatedWinKey.Copy.Ready:
                winKeyAdmin = ElevatedWinKey.Start(SummonByKey);
                break;
            case ElevatedWinKey.Copy.None: // removed outside Bloom (Windows' Apps list): the switch is off again
                Log.Write("win-key helper not installed: switched off");
                Settings.Current.WinKeyAdmin = false;
                Settings.Save();
                break;
            case ElevatedWinKey.Copy.Other when !winKeyOffered:
                winKeyOffered = true;
                ui.BeginInvoke(OfferWinKeyReinstall);
                break;
        }
    }

    /// The installed helper speaks another protocol (an update changed it): installing it again needs the admin.
    private async void OfferWinKeyReinstall()
    {
        if (ConfirmWindow.Ask(null, Tr("Win 키 도우미 업데이트", "Update Win-Key Helper"),
                Tr("이 버전의 Bloom에 맞게 Win 키 도우미를 다시 설치해야 합니다. 설치 전까지 관리자 앱 위에서는 Win 키로 Bloom이 열리지 않습니다.", "The Win-key helper needs to be reinstalled for this version of Bloom. Until then, pressing the Win key over administrator apps will not open Bloom."),
                (Tr("다시 설치", "Reinstall"), MessageBoxResult.Yes), (Tr("나중에", "Later"), MessageBoxResult.No)) != MessageBoxResult.Yes) return;
        var r = await ElevatedWinKey.RunElevated("--install");
        if (r == ElevatedWinKey.Elevated.Done) ApplyHotkeys();
        else if (r == ElevatedWinKey.Elevated.Failed) TellWinKeyInstallFailed(null);
    }

    /// 설정 › 일반 › 관리자 앱 위에서도 Win 키: on installs the helper (UAC), off stops and removes it (UAC). Returns
    /// the switch's state after: a declined or failed install leaves it off. A switch pressed again while one runs
    /// gets the state as it is; the settings page is built again once it ends (it may have been built anew while
    /// Windows asked, with a switch the caller does not hold).
    public async System.Threading.Tasks.Task<bool> SetWinKeyAdmin(bool on, System.Windows.Window? owner)
    {
        if (winKeyAdminBusy) return Settings.Current.WinKeyAdmin;
        winKeyAdminBusy = true;
        try
        {
            if (on)
            {
                var r = await ElevatedWinKey.RunElevated("--install");
                if (r != ElevatedWinKey.Elevated.Done)
                {
                    if (r == ElevatedWinKey.Elevated.Failed) TellWinKeyInstallFailed(owner);
                    return false;
                }
                Settings.Current.WinKeyAdmin = true;
                Settings.Save();
                ApplyHotkeys();
                return true;
            }
            Settings.Current.WinKeyAdmin = false;
            Settings.Save();
            ApplyHotkeys(); // the helper is told to stop before it is removed
            if (await ElevatedWinKey.RunElevated("--remove") != ElevatedWinKey.Elevated.Done)
                ConfirmWindow.Tell(owner, WinKeyLeftTitle, Tr("관리자 승인을 받지 못해 도우미가 설치된 상태로 남았습니다. 꺼진 동안에는 동작하지 않습니다. Windows 설정 › 앱에서 ‘Bloom Win-key helper’를 삭제할 수 있습니다.", "The helper remains installed because administrator approval was not granted. It will not run while turned off. You can uninstall ‘Bloom Win-key helper’ in Windows Settings › Apps."));
            return false;
        }
        finally
        {
            winKeyAdminBusy = false;
            settingsWindow?.Refresh();
        }
    }

    private bool winKeyAdminBusy; // SetWinKeyAdmin is waiting on Windows' prompt

    private static string WinKeyLeftTitle => Tr("Win 키 도우미 유지됨", "Win-Key Helper Still Installed");

    private static void TellWinKeyInstallFailed(System.Windows.Window? owner) =>
        ConfirmWindow.Tell(owner, Tr("Win 키 도우미 설치 실패", "Win-Key Helper Installation Failed"), Tr("도우미를 설치하지 못했습니다. 다시 시도하세요.", "Could not install the helper. Please try again."));

    public void OpenView(Mode mode, string text = "")
    {
        if (!Window.IsShowing) SummonInto(mode, text);
        else Window.Go(mode, text);
    }

    /// Bloom Space Cleaner (one window; a folder given starts a scan of it there).
    public void OpenSpace(string? path)
    {
        EcoMode.Off();
        Window.Dismiss();
        if (spaceWindow is null)
        {
            spaceWindow = new Space.SpaceWindow(path);
            spaceWindow.Closed += (_, _) =>
            {
                spaceWindow = null;
            };
            spaceWindow.Show();
        }
        else if (path is not null) spaceWindow.Scan(path);
        Front(spaceWindow);
    }

    /// Kill Process: a snapshot now, then one every 1.5 s while the view is in front.
    private void OpenProcesses()
    {
        Processes.Reset();
        Processes.Sample();
        OpenView(Mode.Processes);
        if (procTick is null)
        {
            procTick = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromMilliseconds(1500) };
            procTick.Tick += (_, _) =>
            {
                if (!Window.IsShowing || Window.Mode != Mode.Processes)
                {
                    procTick.Stop();
                    return;
                }
                Task.Run(Processes.Sample).ContinueWith(_ => Later(), TaskScheduler.Default);
            };
        }
        procTick.Start();
    }

    public void EndProcess(ProcGroup g, bool force)
    {
        var (ended, refused) = Processes.End(g, force);
        string msg = refused > 0 && ended == 0 ? Tr($"‘{g.Name}’을(를) 끝내지 못했습니다. 관리자 권한으로 실행 중이면 작업 관리자에서 끝내세요", $"Could not close ‘{g.Name}’. If it runs as administrator, end it in Task Manager")
            : refused > 0 ? Tr($"{ended}개 종료, {refused}개 종료 실패", $"{ended} closed, {refused} failed to close")
            : force ? Tr($"‘{g.Name}’ 강제 종료 완료", $"Force closed ‘{g.Name}’") : Tr($"‘{g.Name}’ 창 닫기 요청 완료", $"Requested to close ‘{g.Name}’");
        Window.ShowToast(msg);
        _ = Task.Delay(400).ContinueWith(_ =>
        {
            Processes.Sample();
            Later();
        }, TaskScheduler.Default);
    }

    /// Windows starts the shell again by itself; if it has not after 2.5 s, it is started here.
    public async void RestartExplorer(ProcGroup g)
    {
        Processes.End(g, true);
        Window.ShowToast(Tr("탐색기를 다시 시작하는 중…", "Restarting Explorer…"));
        await Task.Delay(2500);
        if (System.Diagnostics.Process.GetProcessesByName("explorer").Length == 0) Launch.Open("explorer.exe");
        Processes.Sample();
        Later();
    }

    /// A view's own hotkey: opens it, or hides the launcher when that view is already in front.
    public void ToggleView(Mode mode)
    {
        if (Window.IsShowing && Window.IsActive && Window.Mode == mode)
        {
            Window.Dismiss();
            return;
        }
        OpenView(mode);
    }

    /// The clipboard hotkeys (기록 · 상용구): open the view on that tab, or hide the launcher when that tab is in front.
    public void ToggleClipTab(string tab)
    {
        if (Window.IsShowing && Window.IsActive && Window.Mode == Mode.Clipboard && Window.ClipTab == tab)
        {
            Window.Dismiss();
            return;
        }
        Window.PickClipTab(tab);
        OpenView(Mode.Clipboard);
    }

    /// Settings live in their own window; a second call brings it back to the front.
    /// The first-run screens (also "Bloom 둘러보기").
    /// `only` = the pages of this run, null = the full tour. `closed` runs once, when the tutorial window this call
    /// opened (or the one already open) has closed. `env` = what was detected already, so the window does not detect again.
    /// One tutorial window at a time: asked again, the open one comes forward, whichever kind of run it is.
    public void ShowOnboarding(IReadOnlyList<string>? only = null, Action? closed = null, TutorialEnv? env = null)
    {
        if (tour is { } open)
        {
            if (closed is not null) open.Closed += (_, _) => closed(); // the caller waits for the window that is up
            Front(open);
            return;
        }
        EcoMode.Off();
        var w = tour = new OnboardingWindow(this, only, env);
        w.Closed += (_, _) =>
        {
            tour = null;
            closed?.Invoke();
        };
        w.Show();
        Front(w); // just shown: never minimized
    }

    public void OpenSettings() => OpenSettings(null);

    /// 설정 on `page` (null: the one open last), with `filter` in its filter line. A window opened for it is given both as
    /// it is made and builds that one page; one open already goes there.
    public void OpenSettings(string? page, string? filter = null)
    {
        if (Window is null) return; // a start that failed before the launcher: 설정 needs it
        EcoMode.Off();
        Window.Dismiss();
        if (settingsWindow is null)
        {
            settingsWindow = new SettingsWindow(this, page, filter);
            settingsWindow.Closed += (_, _) =>
            {
                settingsWindow = null;
            };
            settingsWindow.Activated += (_, _) => settingsWindow?.Reactivated();
            settingsWindow.Show();
        }
        else
        {
            if (page is not null) settingsWindow.Page(page);
            if (filter is not null) settingsWindow.Filter(filter);
        }
        Front(settingsWindow);
    }

    /// 작업표시줄 꾸미기 on the taskbar of the pointer's monitor.
    public void EditTaskbar()
    {
        if (Window is null) return;
        Window.Dismiss();
        TaskbarEdit.Open(this);
    }

    /// The taskbar page with that 자세히 open (TaskbarMap.FoldOf): 작업표시줄 꾸미기's 세부 설정.
    public void OpenTaskbarSettings(string fold)
    {
        OpenSettings(null);
        settingsWindow?.TaskbarFold(fold);
    }

    /// 설정 opened from outside (`--settings-page`, SettingsHandoff): on that page when this Bloom has it — one of its
    /// categories, or the page of an add-on it has — and as it was (the first screen, new) otherwise. Only the page
    /// shown changes. 작업표시줄 꾸미기 has a key of its own and opens in place of it. True: the window is open.
    public bool OpenSettingsAt(string? key)
    {
        if (key == TaskbarEdit.PageKey)
        {
            EditTaskbar();
            return true;
        }
        bool known = settingsWindow is not { } open || (key is not null && open.Has(key)); // a new window falls back by itself
        OpenSettings(known ? key : null);
        if (settingsWindow is not { } w) return false;
        if (key is not null && !w.Has(key)) Log.Write("settings: no page " + key);
        return true;
    }

    public void OpenChat(ChatThread? t)
    {
        if (!Window.IsShowing) SummonInto(Mode.Chat);
        // An explicit selection never expires. Only automatic resume (TabThread) has a 30-minute limit.
        Window.ShowChat(t ?? Chats.New());
    }

    /// The conversation Tab picks up: the last one, while 이어가기 is on and it was used in the last 30 minutes.
    public ChatThread? TabThread => Settings.Current.TabContinuesLastThread && Recent(Chats.Latest, edge: false) is { Busy: false } last ? last : null;

    /// Ask in a conversation: the one given, else the one Tab picks up, else a new one (`fresh`: always a new one).
    public void Ask(string text, ChatThread? t, bool fresh = false)
    {
        if (t is null && !fresh) t = TabThread;
        t ??= Chats.New();
        if (!t.TryLoad()) return;
        if (!Window.IsShowing) SummonInto(Mode.Chat);
        Window.ShowChat(t);
        Chats.Send(t, FoldedLines.Unfold(text), quick: true); // 빠른 AI; a pasted text's lines come back
    }

    public void DeleteThread(ChatThread t) => DeleteThreads(new[] { t });

    /// The launcher's lists and its quick AI: asked first, as a deleted chat and its files are gone for good. `after`: what
    /// follows only once it was deleted.
    public void AskDeleteThread(ChatThread t, Action? after = null) => Window.Confirm(Tr($"‘{t.Title}’ 대화를 삭제합니다", $"Delete chat ‘{t.Title}’?"),
        Tr("대화와 첨부 파일을 지웁니다. 되돌릴 수 없습니다.", "The chat and its attachments will be deleted. This cannot be undone."),
        new ActionItem
        {
            Title = Tr("삭제", "Delete"),
            Glyph = G.Delete,
            Danger = true,
            StayOpen = true,
            Run = () =>
            {
                DeleteThread(t);
                after?.Invoke();
            },
        });

    /// Several at once (the chat window's 선택): the lists redraw once.
    public void DeleteThreads(IReadOnlyList<ChatThread> list)
    {
        foreach (var t in list)
        {
            Chats.Delete(t);
            Window.Forget(t);
        }
        chatWindow?.Removed(list);
        if (Window.Mode == Mode.Threads) Window.Refresh(false);
    }

    /// AI 채팅 in its own window (cmd:ai, Ctrl+Shift+O in the quick chat): the conversation given, else the last one
    /// while 이어가기 is on and it was used in the last 30 minutes, else a new one. An open window comes forward.
    public void OpenChatWindow(ChatThread? t = null, string? draft = null, IReadOnlyList<string>? files = null)
    {
        if (t is not null && !t.TryLoad()) return;
        bool made = chatWindow is null;
        var w = ChatWindowShown(t);
        if (t is not null && !made) w.Open(t);
        if (draft is { Length: > 0 } || files is { Count: > 0 }) w.Draft(draft, files);
        Front(w);
    }

    /// 디자인 실험실 (cmd:lab): the AI chat window on its lab side, as it was left there.
    public void OpenLab()
    {
        if (!Settings.Current.LabOn) return;
        var w = ChatWindowShown(null);
        w.ShowLab();
        Front(w);
    }

    /// Bloom Lens' 실험실로 보내기, a home block's start card or drop: a new session of the kind, with `files` as its input
    /// (a picture, what was dropped or pasted) or Extract Taste's `address`.
    public void SendToLab(Lab.LabKind kind, IReadOnlyList<string>? files = null, string? address = null)
    {
        if (!Settings.Current.LabOn) return;
        var w = ChatWindowShown(null);
        w.NewExperiment(kind, files, address);
        Front(w);
    }

    /// A home block's listed experiment: its screen in the lab as it was left.
    public void OpenExperiment(Lab.LabSession session)
    {
        if (!Settings.Current.LabOn) return;
        var w = ChatWindowShown(null);
        w.OpenExperiment(session);
        Front(w);
    }

    /// The AI chat window, made and shown (where it was left, ChatWindow.Place) when it isn't open. The launcher hides for
    /// it, unless what it shows is still needed (`keepLauncher`).
    private ChatWindow ChatWindowShown(ChatThread? t, bool keepLauncher = false)
    {
        EcoMode.Off();
        if (!keepLauncher) Window.Dismiss();
        if (chatWindow is not null)
        {
            chatWindow.Reopen(); // hidden while an experiment ran (ChatWindow.HideWhileLabWorks)
            return chatWindow;
        }
        var last = Settings.Current.TabContinuesLastThread ? Recent(Chats.Latest) : null;
        chatWindow = new ChatWindow(this, t ?? last ?? Chats.New());
        chatWindow.Closed += (_, _) =>
        {
            chatWindow = null;
        };
        chatWindow.Place();
        chatWindow.Show();
        return chatWindow;
    }

    /// One of Bloom's own windows in front: back from the taskbar when minimized, activated, and given the foreground
    /// Windows may hold back from a window that didn't take the last input.
    private static void Front(System.Windows.Window w)
    {
        if (Unattended.Holds("Front " + w.GetType().Name)) return; // the restore below activates too
        if (w is ChatWindow chat) chat.Unminimize(); // maximized again if it went down maximized
        else if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
        w.Activate();
        Win32.ForceForeground(new System.Windows.Interop.WindowInteropHelper(w).Handle);
    }

    /// The AI 채팅 shortcut: the window comes forward, or goes down when it is already in front.
    public void ToggleChatWindow()
    {
        if (chatWindow is { IsActive: true, WindowState: not WindowState.Minimized }) chatWindow.WindowState = WindowState.Minimized;
        else OpenChatWindow();
    }

    /// The conversation, if it was used in the last 30 minutes (an older one isn't "the last one" any more). `edge`: one
    /// used exactly 30 minutes ago still counts (Tab's pick leaves it out).
    private static ChatThread? Recent(ChatThread? t, bool edge = true)
    {
        if (t is null) return null;
        long age = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - t.Updated;
        return age < RecentMs || (edge && age == RecentMs) ? t : null;
    }

    private const long RecentMs = 30 * 60 * 1000;

    // ── import ──────────────────────────────────────────────────────────────────────────────────
    /// Pending debounced writes go to disk now (quit, restart, Windows signing out).
    public void SaveAll() => SaveAll(ending: false);

    /// An explicit restart can wait for a failed save to recover. Once the updater or successor is
    /// started, quitting would abandon the pending snapshot and its retry along with this process.
    internal bool SaveForRestart() => SaveForBackup() && Clipboard?.Pending != true;

    // A safety copy must include pending writes to every store it covers. The clipboard stays on this PC.
    private bool SaveForBackup()
    {
        SaveAll();
        if (Chats?.RetryWrites() == false) return false;
        foreach (var store in DataStores.Travelling)
            if (Json.Unwritten(Paths.In(store.File))) return false; // the failed write reports the file
        return true;
    }

    private void SaveAll(bool ending)
    {
        // At import/export an exception aborts the operation. At quit, still save each of the other stores.
        void Run(string name, Action flush)
        {
            if (ending) Step(name, flush);
            else flush();
        }
        Run("documents", DocWindow.FlushAll);
        Run("chats", () => Chats?.Flush());
        foreach (var store in DataStores.All)
            if (store.Flush is { } flush) Run(store.File, flush);
        Run("clipboard", () => Clipboard?.Flush());
        Run("add-on values", Addons.AddonHub.FlushValues);
    }

    // Reads start before the language and notice window are ready. Writes can fail on a worker.
    private void ShowStoreIssue(string file, bool writing, string? copy) => ui.BeginInvoke(DispatcherPriority.Background, () =>
    {
        if (Quitting) return;
        string name = System.IO.Path.GetFileName(file);
        string title = writing ? Tr("파일을 저장하지 못했습니다", "Could not save the file") : Tr("파일을 읽을 수 없습니다", "Could not read the file");
        string detail = writing ? Tr("파일을 저장하지 못했습니다. 저장 위치와 권한을 확인하고 다시 시도하세요.", "Could not save the file. Check the destination and permissions, then try again.")
            : System.IO.Path.GetFileName(copy) ?? Tr($"{name} 파일을 읽지 못했습니다. 파일과 권한을 확인하고 다시 시도하세요.", $"Could not read {name}. Check the file and its permissions, then try again.");
        Notices.Result(false, name, title, detail, keep: true);
    });

    /// `save: false` is the reset: nothing in memory goes back to the data that is about to be deleted.
    /// Quitting on purpose (the tray, 끝내기, --quit): a downloaded update goes in once Bloom has ended. `ask`: a document
    /// window with edits not in its file yet asks first (취소 keeps Bloom running); --quit doesn't (a script waits on it):
    /// Quit keeps them in a copy beside the file.
    public void QuitForGood(bool ask = true)
    {
        if (ask && !DocWindow.SettleAll()) return;
        Updates.ApplyOnQuit();
        Quit();
    }

    /// 설정 > 정보 > 다시 시작해서 업데이트: the updater is told to wait, then Bloom quits as at any quit (everything
    /// saved), the update goes in and the new Bloom starts (unless a document's edits that can't be written yet are kept
    /// by 취소). An updater that can't be started leaves Bloom running as it was, 설정 saying the update failed.
    public void UpdateNow()
    {
        if (!DocWindow.SettleAll() || !SaveForRestart()) return;
        if (!Updates.ApplyAndRestart()) return;
        // the add-on hosts run from their run copy under Paths.Local, not from the install folder Velopack swaps: they
        // are let go like at any quit, and the restarted Bloom takes them over
        Quit();
    }

    /// Windows is signing out or shutting down, and WPF ends Bloom right after: what a quit writes is written now, and
    /// the document windows close without asking (no one is there to answer).
    public void EndingSession() => WriteAndLetGo(save: true);

    /// What every ending writes and lets go of, in this order: the tutorial closed, where the tool windows are (before
    /// the settings are written), the stores, the documents, then the chats (turns under way kept as stopped).
    /// `save: false` is the reset: nothing goes back to the data, a document is still kept.
    private void WriteAndLetGo(bool save)
    {
        Step("setup", StopSetup);
        if (save)
        {
            Step("tutorial", CloseTutorial);
            Step("tools", () => Tools?.Save());
            SaveAll(ending: true);
            Step("usage", UsageExport.Closed);
        }
        Step("documents", DocWindow.RescueAll); // a document is the user's file, kept even by the reset: what can't be written goes to a copy
        DocWindow.Quitting();
        Step("boards", LetGoOfBoards); // each window saves its board; the shares, the board AI and the board MCP stop
        Step("chats", () => Chats?.Shutdown(save));
    }

    // Bloom is ending and writing what it keeps: the tutorial closes before that, so what its close keeps (the pages
    // seen, the home picked) is written with the rest; a restart's close keeps nothing (the tour opens again). What the
    // start had left to open waits for the next start.
    private void CloseTutorial()
    {
        startQueue = null;
        tour?.Close();
    }

    /// Bloom is ending (a quit, a restart, the reset): work still under way stops instead of opening or changing anything.
    public bool Quitting { get; private set; }

    /// Each step runs on its own: one that throws (or a start that failed part way left unmade) is logged and the rest
    /// still run, so Bloom always ends.
    public void Quit(bool save = true)
    {
        Quitting = true;
        Ahead.Stop();
        SystemEffects.ClockChanged -= SyncAlarm;
        SystemEffects.ClockChanged -= AskShortcutsAgain;
        CalcHistory.Changed -= Later;
        StoreIssue.Found -= ShowStoreIssue;
        Log.Write("quit");
        Step("signals", Program.StopListening); // another start now waits for this one to end instead of telling it (Program.Main)
        // the Win key goes back to Windows first: a tap while the saving below runs opens Start, not a launcher that is ending
        Step("win key", () => winKey?.Dispose());
        Step("win key helper", () => winKeyAdmin?.Dispose());
        Step("taskbar edit", TaskbarEdit.Quit); // its last changes are saved with the rest below
        EcoMode.Off(); // the saving below runs at full speed
        Step("schedule", StopSchedule);
        Step("music", Music.MusicPlayer.StopDirect);
        Step("quick", Quick.Cancel);
        stalls?.Dispose(); // the saving and shutting down below may hold the UI thread on purpose
        WriteAndLetGo(save);
        Step("toasts", WindowsToasts.Stop); // PillTaskbar shows Windows' banners again
        Step("run card", RunCardLink.Stop);
        Step("t3", T3Link.Stop);
        Step("status cell", Addons.StatusCell.Stop); // its clicks go to Windows' own panel again
        Step("add-ons", Addons.AddonHub.Quit); // let go, not stopped: the host unloads by itself unless the next Bloom takes it over
        Step("clipboard", () => Clipboard?.Dispose());
        Step("hotkeys", () => Shortcuts?.Dispose());
        Step("tray", () => tray?.Dispose());
        Step("lab browser", Lab.HeadlessBrowser.Stop); // the headless browser of the Lab, when one was started
        Step("embedded everything", StopEverything); // it saves its index and ends with Bloom
        Step("everything", () => Everything?.Dispose());
        Step("apps", () => Apps?.Dispose());
        if (Window is not null) Window.AllowClose = true;
        Application.Current.Shutdown();
    }

    /// One step of ending Bloom: a throw goes to the log and the steps after it still run.
    private static void Step(string what, Action step)
    {
        try
        {
            step();
        }
        catch (Exception e)
        {
            Log.Error("ending: " + what, e);
        }
    }
}
