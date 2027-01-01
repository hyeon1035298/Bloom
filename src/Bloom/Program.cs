using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using Bloom.App;
using Bloom.Core;
using Velopack;

[assembly: System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]

namespace Bloom;

internal static class Program
{
    /// Args: --data <dir> (dev copy with its own data), --show, --settings, --tour (the whole tutorial), --quit, --no-hook,
    ///       --no-tray, --display=<n> (dev: open on that monitor), --capture <dir> (render the
    ///       views to PNG files and exit), --autostart (started at sign-in: the Run key, or the logon task
    ///       while an add-on is on).
    ///       --export <file> (the settings into a file, the same as 설정 > 정보 > 설정 내보내기; Bloom must not be running).
    ///       --restart-from <pid> / --reset-from <pid> (started by a Bloom that is quitting: wait for it, then start).
    ///       --uninstall-from <pid> [--wipe] (설정 > 정보 > Bloom 삭제: wait for it, delete the data when asked, run the
    ///       setup's uninstaller; nothing starts).
    ///       --mcp <pipe> [<conversation>] (started by Claude Code or Codex: the "bloom" MCP server, carried to the
    ///       running Bloom; Codex's runs name their conversation, whose chat then asks the user for each action).
    ///       --mcp-proxy <pipe> <conversation> <source> <name> (started by Codex: another MCP server the user switched on,
    ///       started here and asked about in that conversation's chat before each tool call).
    ///       --console-window <pid> (a notice card's click: the console window of that process as the exit code; nothing
    ///       starts).
    ///       --claude-approve [--data <dir>] (Claude Code's PermissionRequest hook: the request to the running Bloom's
    ///       card, its answer as the hook's JSON; nothing starts).
    ///       --open <file> (Explorer's 연결 프로그램: a .md or other text file in its document window, an audio file in the
    ///       mini player — handed to the running Bloom, else Bloom starts in the tray with it open, without the launcher).
    ///       --record <x> <y> <w> <h> <file.mp4> <-|sys|mic|sys+mic> (started by a Bloom that records the screen: the
    ///       recording in a process of its own, driven over stdin/stdout; nothing else starts).
    ///       --ocr-reader <pid> (started by a Bloom that reads screen text: RapidOCR in a process of its own, driven over
    ///       stdin/stdout, ending with that Bloom or a minute unused; nothing else starts).
    ///       --everything-run <Everything.exe> <args…> (started by Bloom: that Everything started, then this process ends,
    ///       so Everything does not run as Bloom's child; nothing else starts).
    ///       --board-mcp [<pipe>] (started by an agent: the "bloom-board" MCP server, carried to the running Bloom's board
    ///       pipe, apart from --mcp's; nothing else starts).
    ///       bloom://board/join?… or --open <board share link> (a shared board: handed to the running Bloom, else Bloom
    ///       starts in the tray with it open, as --open does with a file); --open <file.bloomboard> (a new board from it).
    [STAThread]
    private static int Main(string[] args)
    {
        // Claude Code or Codex starting Bloom's MCP server: a relay to the running Bloom, before anything else
        if (args.Length is 2 or 3 && args[0] == "--mcp") return App.Mcp.McpBridge.Run(args[1], args.Length == 3 ? args[2] : null);
        // an agent starting the board MCP (Board\Mcp\BoardMcpBridge.cs): a relay to the running Bloom's board pipe, which
        // is not the pc tool's (ADR 0003); no pipe named: the installed Bloom's
        if (args.Length is 1 or 2 && args[0] == Board.App.BoardAiCoordinator.BoardMcpFlag) return Board.Mcp.BoardMcpBridge.Run(args.Length == 2 ? args[1] : null);
        if (args.Length == 5 && args[0] == "--mcp-proxy") return App.Mcp.McpProxy.Run(args[1], args[2], args[3], args[4]);
        // a notice card's click asking which console window a CLI runs in (Native\SessionWindow.cs): this run attaches to
        // that console instead of the running Bloom, answers in its exit code and ends
        if (args.Length == 2 && args[0] == Native.SessionWindow.ProbeArg) return Native.SessionWindow.Probe(args[1]);
        // the Run Card's 정지 (Native\SessionStop.cs): Esc into that console from this run, never the running Bloom
        if (args.Length == 2 && args[0] == Native.SessionStop.EscArg) return Native.SessionStop.Esc(args[1]);
        // Claude Code's PermissionRequest hook (설정 > 알림 > 알림 카드에서 승인): carries the request to the running Bloom's card
        // and prints its answer; no answer (Bloom not running, 터미널에서 답하기) leaves the terminal's own question
        if (args.Length >= 1 && args[0] == App.ClaudeApprovalHook.Arg) return App.ClaudeApprovalHook.Run(args);
        // a screen recording (Ocr\ScreenRecorder.cs): its frames, encoder and sound live and die with this process
        if (args.Length >= 1 && args[0] == Ocr.ScreenRecorder.Arg) return Ocr.ScreenRecorder.Run(args);
        // the OCR reader (Ocr\OcrReader.cs): ONNX Runtime and the models live and die with this process
        if (args.Length >= 1 && args[0] == Ocr.OcrReader.Arg) return Ocr.OcrReader.Run(args);
        // the embedded Everything's start (Search\EmbeddedEverything.cs): this process is only the go-between
        if (args.Length >= 2 && args[0] == Search.EmbeddedEverything.RunArg) return Search.EmbeddedEverything.RunDetached(args[1..]);
        // the setup's install / update / uninstall steps start Bloom with their own arguments and end in Run. A downloaded
        // update never goes in at a start of Velopack's choosing (a second Bloom started only to signal the first would
        // close it): Updates.ApplyAtStart and Updates.ApplyOnQuit do that.
        VelopackApp.Build()
            .SetAutoApplyOnStartup(false)
            .OnBeforeUninstallFastCallback(_ =>
            {
                var hook = System.Diagnostics.Stopwatch.StartNew();
                // the Run entry, Claude Code's approval hook and Explorer's 연결 프로그램 would point at a removed exe
                Autostart.Set(false);
                LogonTask.Remove();
                Ai.ClaudeHooks.Remove();
                FileAssoc.Set(false);
                // the embedded Everything runs from the data folder, but ends with the app it came with, and its index with it
                RemoveEverything(Paths.InstalledLocal);
                // 설정 › 데이터 › Bloom 삭제 asked for the admin's approval already: no second prompt for the same thing
                if (Environment.GetEnvironmentVariable(UninstallAskedVariable) is null) RemoveEverythingService(VelopackHookLimit - hook.Elapsed);
            })
            .Run();
        var opt = new Options();
        bool quit = false;
        string? export = null;
        int resetFrom = -1, restartFrom = -1, uninstallFrom = -1;
        bool wipe = false;
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            switch (a)
            {
                case "--data":
                    if (i + 1 == args.Length) return 2;
                    opt.Data = args[++i];
                    break;
                case "--capture" when i + 1 < args.Length:
                    opt.CaptureDir = args[++i];
                    break;
                case "--qa-chat" when i + 1 < args.Length:
                    opt.ChatFile = args[++i];
                    break;
                case "--qa-warm" when i + 1 < args.Length:
                    opt.WarmFile = args[++i];
                    break;
                case "--qa-glass" when i + 1 < args.Length:
                    opt.GlassFile = args[++i];
                    break;
                case "--qa-chrome" when i + 1 < args.Length:
                    opt.ChromeDir = args[++i];
                    break;
                case "--qa-model" when i + 1 < args.Length:
                    opt.QaModel = args[++i];
                    break;
                case "--qa-effort" when i + 1 < args.Length:
                    opt.QaEffort = args[++i];
                    break;
                case "--qa-set" when i + 1 < args.Length:
                    opt.QaSet = args[++i];
                    break;
                case "--qa-paste" when i + 1 < args.Length:
                    opt.PasteFile = args[++i];
                    break;
                case "--qa-ocr" when i + 1 < args.Length:
                    opt.OcrFile = args[++i];
                    break;
                case "--qa-ocr-sheet" when i + 2 < args.Length:
                    opt.OcrSheet = new[] { args[i + 1], args[i + 2] };
                    i += 2;
                    break;
                case "--qa-live" when i + 2 < args.Length:
                    opt.LiveRect = args[i + 1].Split(',').Select(int.Parse).ToArray();
                    opt.LiveDir = args[i + 2];
                    i += 2;
                    break;
                case "--qa-live-seconds" when i + 1 < args.Length:
                    opt.LiveSeconds = int.Parse(args[++i]);
                    break;
                case "--qa-pick" when i + 1 < args.Length:
                    opt.PickDir = args[++i];
                    break;
                case "--qa-lens" when i + 2 < args.Length:
                    opt.LensQa = args[(i + 1)..].TakeWhile(a => !a.StartsWith("--", StringComparison.Ordinal)).ToArray();
                    i += opt.LensQa.Length;
                    break;
                case "--qa-translate":
                    opt.QaTranslate = true;
                    break;
                case "--lang" when i + 1 < args.Length:
                    opt.Lang = args[++i];
                    break;
                case "--qa-measure" when i + 1 < args.Length:
                    opt.MeasureSeconds = int.TryParse(args[++i], out int ms) ? ms : 60;
                    break;
                case "--qa-summon" when i + 1 < args.Length:
                    opt.SummonRounds = int.TryParse(args[++i], out int rounds) ? Math.Clamp(rounds, 1, 50) : 10;
                    break;
                case "--qa-responsive" when i + 1 < args.Length:
                    opt.ResponsiveRounds = int.TryParse(args[++i], out int responsive) ? Math.Clamp(responsive, 1, 10) : 3;
                    break;
                case "--qa-md" when i + 1 < args.Length:
                    opt.MdBenchFile = args[++i];
                    break;
                case "--qa-md-in" when i + 1 < args.Length:
                    opt.MdBenchIn = args[++i];
                    break;
                case "--qa-md-rounds" when i + 1 < args.Length:
                    opt.MdBenchRounds = int.TryParse(args[++i], out int mdRounds) ? Math.Clamp(mdRounds, 1, 20) : 5;
                    break;
                case "--qa-space" when i + 1 < args.Length:
                    opt.SpaceDir = args[++i];
                    break;
                case "--qa-space-path" when i + 1 < args.Length:
                    opt.SpacePath = args[++i];
                    break;
                case "--qa-ask" when i + 1 < args.Length:
                    opt.QaAsk = args[++i];
                    break;
                case "--show":
                    opt.Show = true;
                    break;
                case DocHandoff.Arg when i + 1 < args.Length:
                    opt.Open = args[++i];
                    break;
                case "--settings":
                    opt.Settings = true;
                    break;
                case "--tour":
                    opt.Tour = true;
                    break;
                case SettingsHandoff.Arg when i + 1 < args.Length:
                    opt.Settings = true;
                    opt.SettingsPage = SettingsHandoff.Parse(args[++i]);
                    break;
                case "--reset-from" when i + 1 < args.Length:
                    resetFrom = int.TryParse(args[++i], out int pid) ? pid : 0;
                    break;
                case "--restart-from" when i + 1 < args.Length:
                    restartFrom = int.TryParse(args[++i], out int rpid) ? rpid : 0;
                    break;
                case "--uninstall-from" when i + 1 < args.Length:
                    uninstallFrom = int.TryParse(args[++i], out int upid) ? upid : 0;
                    break;
                case "--unattended":
                    opt.AfterUnattended = true;
                    break;
                case "--wipe":
                    wipe = true;
                    break;
                case "--export" when i + 1 < args.Length:
                    export = args[++i];
                    break;
                case "--quit":
                    quit = true;
                    break;
                case "--autostart":
                    opt.Autostart = true;
                    break;
                case "--no-hook":
                    opt.NoHook = true;
                    break;
                case "--no-tray":
                    opt.NoTray = true;
                    break;
                case "--demo":
                    opt.Demo = true;
                    break;
                case "--notes-from" when i + 1 < args.Length:
                    opt.NotesFrom = args[++i];
                    break;
                case "--qa-scale" when i + 1 < args.Length:
                    opt.QaScale = double.TryParse(args[++i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double qs) && qs is >= 1 and <= 4 ? qs : null;
                    break;
                default:
                    if (a.StartsWith("--display=", StringComparison.Ordinal) && int.TryParse(a["--display=".Length..], out int d)) opt.Display = d;
                    else if (a.StartsWith(Board.Host.ShareLink.JoinPrefix, StringComparison.OrdinalIgnoreCase)) opt.BoardLink = a;
                    break;
            }
        }
        if (opt.MissingData) return 2;
        Paths.Init(opt.Data);
        if (uninstallFrom >= 0) return Uninstall(uninstallFrom, wipe);
        // the setup's Start-menu shortcut starts Bloom without arguments: that opens the launcher (the Run entry has --autostart)
        if (args.Length == 0 && Updates.Installed) opt.Show = true;
        if (resetFrom >= 0) Reset(resetFrom);
        else if (restartFrom >= 0) WaitFor(restartFrom);
        // the QA run that started this one is over and no one is there for the first-run screens: its part done, it ends
        if (opt.AfterUnattended) return 0;

        if (BoardLinkHandoff.IsLink(opt.Open)) (opt.BoardLink, opt.Open) = (opt.Open, null); // a share link, not a file
        opt.Open = FullPath(opt.Open); // from the folder it was started in (this process moves to the home folder below)

        string id = Paths.InstanceId;
        using var mutex = new Mutex(true, @"Local\" + id, out bool first);
        if (!first && opt.Open is { } doc && !quit)
        {
            // the running Bloom opens it. One still starting has no pipe yet: waited for (30 s). One that has just quit lets
            // go of the mutex: this start takes it and opens the file itself (Explorer starts one Bloom per file selected).
            // A file that doesn't open says so in a message box.
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!first)
            {
                switch (DocHandoff.Send(DocHandoff.Pipe, doc))
                {
                    case LinePipe.Answer.Done:
                        return 0;
                    case LinePipe.Answer.Refused:
                        DocHandoff.Tell(doc, DocHandoff.Refused);
                        return 5;
                    case LinePipe.Answer.Silent:
                        DocHandoff.Tell(doc, Tr("실행 중인 Bloom이 응답하지 않았습니다", "The running instance of Bloom did not respond"));
                        return 7;
                }
                if (clock.ElapsedMilliseconds > 30000)
                {
                    DocHandoff.Tell(doc, Tr("Bloom이 30초 안에 준비되지 않았습니다", "Bloom was not ready within 30 seconds"));
                    return 6;
                }
                Thread.Sleep(150);
                first = Take(mutex);
            }
        }
        if (!first && opt.BoardLink is { } boardLink && !quit)
        {
            // a shared board, handed over as a file is above (the link holds the share's key: it is never logged or shown)
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!first)
            {
                switch (BoardLinkHandoff.Send(BoardLinkHandoff.Pipe, boardLink))
                {
                    case LinePipe.Answer.Done:
                        return 0;
                    case LinePipe.Answer.Refused:
                        BoardLinkHandoff.Tell(BoardLinkHandoff.Refused);
                        return 5;
                    case LinePipe.Answer.Silent:
                        BoardLinkHandoff.Tell(Tr("실행 중인 Bloom이 응답하지 않았습니다", "The running instance of Bloom did not respond"));
                        return 7;
                }
                if (clock.ElapsedMilliseconds > 30000)
                {
                    BoardLinkHandoff.Tell(Tr("Bloom이 30초 안에 준비되지 않았습니다", "Bloom was not ready within 30 seconds"));
                    return 6;
                }
                Thread.Sleep(150);
                first = Take(mutex);
            }
        }
        if (!first && opt.SettingsPage is { } page && !quit)
        {
            // the running Bloom opens that page. One still starting has no pipe yet: waited for (30 s). One older than the
            // argument has its .Settings signal but never such a pipe: the signal, 설정's first screen as `--settings`
            // alone. One quitting closes the pipe without a word or doesn't answer while its signal is still there: tried
            // again until it lets go of the mutex, which this start then takes to open the page itself. One that refuses,
            // or doesn't answer for 30 s, gets the signal.
            // a Bloom that is starting makes its signal next to the pipe it is still making: a signal with no pipe means
            // an older Bloom only after this long
            const int OlderBloomGraceMs = 1000;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            bool seen = false;
            while (!first)
            {
                seen |= LinePipe.Listening(SettingsHandoff.Pipe);
                var said = SettingsHandoff.Send(SettingsHandoff.Pipe, page);
                if (said == LinePipe.Answer.Done) return 0;
                if (said == LinePipe.Answer.Refused || clock.ElapsedMilliseconds > 30000 || (!seen && clock.ElapsedMilliseconds > OlderBloomGraceMs && Signals(id + ".Settings"))) break;
                Thread.Sleep(150);
                first = Take(mutex);
            }
        }
        if (!first && export is not null) return 3; // quit Bloom first: it may hold unsaved settings
        // at sign-in both the logon task and the Run entry may start Bloom: the later start ends without opening the launcher
        if (!first && opt.Autostart) return 0;
        if (!first)
        {
            // the running Bloom is told. One still starting has no signals yet and one quitting has closed them (Host.Quit):
            // tried again until the signal is there, or until that Bloom lets go of the mutex, which this start then takes
            // to go on as the first
            const int SignalWaitMs = 15000, SignalRetryMs = 150;
            string signal = quit ? ".Quit" : opt.Settings ? ".Settings" : ".Show";
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!first)
            {
                if (EventWaitHandle.TryOpenExisting(@"Local\" + id + signal, out var h))
                {
                    h.Set();
                    h.Dispose();
                    return 0;
                }
                if (clock.ElapsedMilliseconds > SignalWaitMs) return 0;
                Thread.Sleep(SignalRetryMs);
                first = Take(mutex);
            }
        }
        if (quit) return 0; // nothing running: never start just to quit
        if (export is not null)
        {
            // straight from the data on disk, so only while no Bloom is holding newer settings in memory
            try
            {
                SettingsTransfer.Export(Path.GetFullPath(export), typeof(Host).Assembly.GetName().Version?.ToString(3) ?? "");
                return 0;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
            {
                Log.Write("export: " + e.Message);
                return 4;
            }
        }

        if (Updates.ApplyAtStart(args)) return 0; // an update downloaded earlier goes in; Bloom starts again in it

        // apps started from Bloom take over its working folder: never the install folder, which an update has to move
        // aside (an app left running from there kept every update from going in). Relative dev/QA paths stay valid.
        static string? Full(string? path) => path is null ? null : Path.GetFullPath(path);
        (opt.CaptureDir, opt.GlassFile, opt.ChatFile, opt.PasteFile) = (Full(opt.CaptureDir), Full(opt.GlassFile), Full(opt.ChatFile), Full(opt.PasteFile));
        opt.WarmFile = Full(opt.WarmFile);
        opt.ChromeDir = Full(opt.ChromeDir);
        (opt.OcrFile, opt.SpaceDir, opt.SpacePath) = (Full(opt.OcrFile), Full(opt.SpaceDir), Full(opt.SpacePath));
        Directory.SetCurrentDirectory(Paths.Home);

        if (opt.Unattended) Native.Unattended.Begin(); // before any window: none of this run's takes the foreground
        Native.UnusedCom.GivenBackInQuiet(System.Windows.Threading.Dispatcher.CurrentDispatcher);
        // Only the instance staying up reads the settings. Let WPF and the handoff listeners start during the JSON read.
        var host = new Host(opt);
        var settings = host.ReadSettings();
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Activated += (_, _) => host.Ahead.Active(true);
        app.Deactivated += (_, _) => host.Ahead.Active(false);
        app.DispatcherUnhandledException += (_, e) =>
        {
            Log.Write("[ui] " + e.Exception);
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write("fatal " + e.ExceptionObject);
        // every ending of its own leaves this line; a log that stops without it means Bloom was ended from outside
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Log.Write($"ended ({Environment.ExitCode})");
        // WPF shuts Bloom down right after this, even when only asked (another program can send the question too): the
        // document windows must not stop to ask while Windows signs out
        app.SessionEnding += (_, e) =>
        {
            Log.Write($"session ending ({e.ReasonSessionEnding})");
            host.EndingSession();
        };
        // Bloom opened twice in a row: the second start waits for the show signal (above) and sets it just after this
        // start opened the launcher, which that signal must not close again. A later signal toggles the launcher.
        const int OwnOpeningGraceMs = 3000;
        System.Diagnostics.Stopwatch? opened = null; // since this start opened the launcher
        app.Startup += (_, _) =>
        {
            // first: a start handing a file over waits for this pipe; what it hands over opens once the start is done
            DocHandoff.Listen(DocHandoff.Pipe, path => app.Dispatcher.InvokeAsync(() => host.OpenHanded(path)).Task);
            BoardLinkHandoff.Listen(BoardLinkHandoff.Pipe, link => app.Dispatcher.InvokeAsync(() => host.OpenBoardLink(link)).Task);
            SettingsHandoff.Listen(SettingsHandoff.Pipe, key => app.Dispatcher.InvokeAsync(() => host.OpenSettingsAt(key)).Task);
            // the other starts' signals before the start itself: a start that fails part way can still be shown, opened
            // on 설정 or quit (the launcher not made yet: show and 설정 do nothing, quit just ends)
            Listen(id + ".Show", () =>
            {
                if (host.Window is { IsShowing: true, IsActive: true } && opened is { ElapsedMilliseconds: < OwnOpeningGraceMs }) return;
                host.Summon();
            });
            Listen(id + ".Settings", host.OpenSettings);
            Listen(id + ".Quit", () => // a script waits on it (install.ps1): nothing asks
            {
                if (host.Window is null) app.Shutdown();
                else host.QuitForGood(ask: false);
            });
            try
            {
                host.Start(settings.GetAwaiter().GetResult());
                // the start opens the launcher at once (StartQueue); a key's or another start's opening waits for this to end
                if (host.Window is { IsShowing: true }) opened = System.Diagnostics.Stopwatch.StartNew();
            }
            catch (Exception e)
            {
                Log.Error("start", e);
                // the steps Bloom works without catch their own failures (Host.Optional); one that gets here leaves no
                // launcher, keys, tray or first window, so this process ends and lets go of the mutex instead of running unseen
                MessageBox.Show(Tr("Bloom을 시작하지 못했습니다. 다시 열어 보세요.", "Bloom couldn't start. Try opening it again."), "Bloom", MessageBoxButton.OK, MessageBoxImage.Error);
                app.Shutdown();
            }
        };
        app.Run();
        return 0;
    }

    /// The reset (설정 > 정보 > Bloom 초기화): once the Bloom that asked for it has ended, both data folders go and
    /// are made again empty, so this start is a first run.
    private static void Reset(int oldPid)
    {
        WaitFor(oldPid);
        StopAddons();
        StopEverything();
        LogonTask.Remove(); // the add-ons are off in the fresh settings
        DeleteData();
        Paths.Init(Paths.IsDev ? Paths.Data : null);
        Log.Write("reset: data deleted, starting fresh");
    }

    /// The uninstall (설정 > 정보 > Bloom 삭제): once the Bloom that asked for it has ended, the data folders go when
    /// asked (nothing is logged after that, which would make them again), then the setup's uninstaller removes the app;
    /// it ends this process too, which runs from the app's folder.
    private static int Uninstall(int oldPid, bool wipe)
    {
        WaitFor(oldPid);
        StopAddons();
        UninstallData(wipe);
        if (Updates.Uninstaller() is not { } updater) return 0;
        var psi = new System.Diagnostics.ProcessStartInfo(updater) { UseShellExecute = false };
        psi.ArgumentList.Add("--silent");
        psi.ArgumentList.Add("--uninstall");
        Environment.SetEnvironmentVariable(UninstallAskedVariable, "1"); // the uninstaller and the step it starts inherit it
        Bloom.Ai.ChildProcess.Spawn(psi);
        return 0;
    }

    /// 설정 › 정보 › Bloom 삭제's data step: the embedded Everything's folder always (RemoveEverything), both data folders
    /// when the data goes.
    internal static void UninstallData(bool wipe)
    {
        RemoveEverything(Paths.Local);
        if (wipe) DeleteData();
    }

    /// Every uninstall (설정's 삭제 keeping the data or not, and Windows' Apps list through the setup's hook): the embedded
    /// Everything ended, then its folder in `local` deleted. Its run copy, ini and index (every file name on the PC,
    /// 36–405 MB) never stay behind, whatever was chosen for the data. The user's own Everything and the Everything
    /// service are not touched here.
    internal static void RemoveEverything(string local)
    {
        StopEverything();
        if (!DataWipe.DeleteIn(local, Search.EmbeddedEverything.FolderName)) Log.Write("everything: its folder stayed after the uninstall");
    }

    /// Set for the setup's uninstaller when Bloom's own 삭제 started it: what needs the admin's approval was asked for
    /// there (Host.UninstallElevated), approved or refused.
    private const string UninstallAskedVariable = "BLOOM_UNINSTALL_ASKED";

    /// The add-on hosts the quitting Bloom left running (they wait a few seconds for a new Bloom) are stopped and waited
    /// for: explorer lets go of the run copy in the local data folder and the host of its state files.
    private static void StopAddons()
    {
        try
        {
            Bloom.Addons.AddonHub.StopAll();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Log.Error("add-ons", e);
        }
    }

    /// Velopack ends its uninstall step's hook after 30 s; what it does stays a few seconds under that.
    private static readonly TimeSpan VelopackHookLimit = TimeSpan.FromSeconds(27);

    /// Windows' Apps list uninstalls Bloom without Bloom's own 삭제: Bloom's service of '모든 드라이브 빠르게 찾기' and its
    /// folder (EmbeddedEverything.RemovalArgs) are removed with one more UAC prompt, waited for at most `left`. Refused
    /// or too slow: they stay (a separately installed Everything's service is never Bloom's to remove).
    private static void RemoveEverythingService(TimeSpan left)
    {
        try
        {
            if (Search.EmbeddedEverything.RemovalArgs(false, App.ElevatedWinKey.Offered, WinKey.EverythingSetup.Service(), Directory.Exists(WinKey.EverythingSetup.InstallDir)) is not { } args) return;
            if (left <= TimeSpan.Zero || !App.ElevatedWinKey.RunElevated(args).Wait(left)) Log.Write("everything: the service's removal did not finish within the uninstall step");
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or UnauthorizedAccessException or AggregateException)
        {
            Log.Error("everything: service removal", e);
        }
    }

    /// The embedded Everything a Bloom that ended left running (its quit waits only so long): it holds its index in the
    /// local data folder and runs from there. Asked to end, then ended.
    private static void StopEverything()
    {
        try
        {
            Search.EmbeddedEverything.StopInstance(Paths.InstanceId, TimeSpan.FromSeconds(5));
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
        {
            Log.Error("everything", e);
        }
    }

    /// Both data folders (settings, chats, favorites … and the local caches and logs), retried while a file still closes;
    /// the junctions inside (Codex's sessions) are unlinked, never followed.
    private static void DeleteData()
    {
        foreach (string dir in new[] { Paths.Data, Paths.Local }.Distinct().Where(Paths.Deletable).ToList())
            DataWipe.DeleteRoot(dir);
    }

    /// The Bloom that started this one (restart, reset) has to end first: it holds the mutex and the data.
    private static void WaitFor(int oldPid)
    {
        try
        {
            using var old = System.Diagnostics.Process.GetProcessById(oldPid);
            old.WaitForExit(15000);
        }
        catch (ArgumentException)
        {
            // already gone
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // the id now belongs to a process this one can't open: ours is gone
        }
    }

    /// The single-instance mutex, when the Bloom that held it has ended (abandoned or let go): this start's now.
    private static bool Take(Mutex mutex)
    {
        try
        {
            return mutex.WaitOne(0);
        }
        catch (AbandonedMutexException)
        {
            return true; // its Bloom ended without letting go: the mutex is this thread's all the same
        }
    }

    /// A path made full; null for none, or for one that isn't a path.
    private static string? FullPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    /// Whether a running Bloom listens for that signal (Listen).
    private static bool Signals(string name)
    {
        if (!EventWaitHandle.TryOpenExisting(@"Local\" + name, out var h)) return false;
        h.Dispose();
        return true;
    }

    /// The signals' events and their waits, held for the life of the process.
    private static readonly List<(EventWaitHandle Event, RegisteredWaitHandle Wait)> signals = [];

    /// A named event another start of the app sets (second instance → show / settings / quit). Waited on by the thread
    /// pool's wait thread, which serves many handles, not by a thread of its own.
    private static void Listen(string name, Action act)
    {
        var ev = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\" + name);
        var wait = ThreadPool.RegisterWaitForSingleObject(ev, (_, _) => Application.Current?.Dispatcher.BeginInvoke(act), null, Timeout.Infinite, executeOnlyOnce: false);
        signals.Add((ev, wait));
    }

    /// Bloom is ending: the signals close first, so another start no longer finds them and waits for the mutex instead
    /// of telling a Bloom that is going away.
    internal static void StopListening()
    {
        foreach (var (ev, wait) in signals)
        {
            wait.Unregister(null);
            ev.Dispose();
        }
        signals.Clear();
    }
}
