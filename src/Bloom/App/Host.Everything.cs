using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Bloom.Core;
using Bloom.Native;
using Bloom.Search;
using Bloom.Ui;
using Bloom.WinKey;

namespace Bloom.App;

/// 내장 Everything (Search\EmbeddedEverything.cs) in a running Bloom: started and stopped as the settings and the user's
/// own Everything say (at the start, when a setting is saved, when the launcher opens, and every 45 s while it is wanted),
/// its first finished index told once on a card, its window opened from the launcher, the 설정 › 런처 line's status, and
/// '모든 드라이브 빠르게 찾기'.
internal sealed partial class Host
{
    private EmbeddedEverything embedded = null!;
    private EmbeddedEverything.Force everythingForce;
    private bool everythingLive; // an ordinary run: QA pictures and the recording mode start no Everything
    private (bool Files, bool On, bool Work) everythingWanted;
    private Task everythingTail = Task.CompletedTask; // the start and stop steps, one after another off the UI thread
    private int everythingStarts; // start steps asked for and not done yet
    private bool everythingStopping; // recheck the switches when the pending stop returns
    private DispatcherTimer? everythingWatch;
    private int indexedStart = -1; // the start (EmbeddedEverything.Starts) whose index was built, -1: none
    private bool EverythingIndexed => indexedStart == embedded.Starts; // the running embedded one finds its probe file
    private int? everythingFiles; // the files the answering Everything holds, as last counted for 설정 › 런처
    private DateTime everythingCounted;
    private DispatcherTimer? everythingGuard; // while it is wanted: the user's Everything came up, or it ended unasked
    private bool everythingFailed; // its last start did not come up (the line says so; the next summon tries again)
    private DateTime everythingNotBefore; // a sign-in start: the user's own Everything comes up first

    /// At sign-in Bloom's logon task runs before the Run entries that start the user's own Everything: how long it is
    /// waited for when the user has one. The guard (EverythingGuardEvery) stops the embedded one when it comes later.
    private static readonly TimeSpan UserEverythingGrace = TimeSpan.FromSeconds(75);

    private static readonly TimeSpan EverythingGuardEvery = TimeSpan.FromSeconds(45);

    /// How long a quit waits for the embedded Everything to save its index and end before ending it.
    private static readonly TimeSpan EverythingStopWait = TimeSpan.FromSeconds(5);

    private void MakeEverything()
    {
        everythingForce = EmbeddedEverything.Forced(Environment.GetEnvironmentVariable(EmbeddedEverything.ForceVariable), Paths.IsDev);
        Everything = new EverythingClient(Paths.InstanceId, everythingForce != EmbeddedEverything.Force.None);
        embedded = new EmbeddedEverything(Paths.InstanceId, Paths.Local, Paths.AppDir);
        if (everythingForce != EmbeddedEverything.Force.None) Log.Write($"everything: test switch {everythingForce}");
    }

    /// StartLive: the first look, then one at each settings save that moved its switches. Not in the recording mode.
    private void StartEverything()
    {
        if (everythingLive || Opt.Demo) return;
        everythingLive = true;
        var s = Settings.Current;
        everythingWanted = (s.FilesInRoot, s.EmbeddedEverything, s.EverythingWork);
        embedded.Work = s.EverythingWork;
        Settings.Saved += () =>
        {
            var now = Settings.Current;
            var (before, wanted) = (everythingWanted, (now.FilesInRoot, now.EmbeddedEverything, now.EverythingWork));
            if (wanted == before) return;
            everythingWanted = wanted;
            ui.BeginInvoke(() =>
            {
                if (!everythingLive || Quitting) return;
                embedded.Work = now.EverythingWork;
                SyncEverything();
                // what it indexes changed under a running one: started again with the new settings
                if (!everythingStopping && everythingWanted.Work != before.Work && everythingGuard is not null && embedded.Running)
                {
                    StoppedEverything();
                    _ = StartStep(() => embedded.Restart(everythingForce), WatchIndex);
                }
                EmbeddedEverything.RaiseChanged(); // the line's words follow the switches also when nothing starts or stops
            });
        };
        FirstSyncEverything();
    }

    /// The first look; at sign-in (`--autostart`) on a PC where the user has an Everything of their own, only after
    /// UserEverythingGrace, so the embedded one does not start ahead of it.
    private async void FirstSyncEverything()
    {
        if (Opt.Autostart && everythingForce == EmbeddedEverything.Force.None && await Task.Run(UserHasEverything))
        {
            everythingNotBefore = DateTime.UtcNow + UserEverythingGrace;
            Log.Write($"everything: sign-in, the user's own Everything given {UserEverythingGrace.TotalSeconds:0} s");
            await Task.Delay(UserEverythingGrace);
            everythingNotBefore = default; // the wait is over whatever the two clocks say
        }
        SyncEverything();
    }

    /// The user has an Everything of their own: installed (EverythingClient.ExePath), or its "Everything" service (Bloom's
    /// has another name).
    private static bool UserHasEverything()
    {
        try
        {
            return EverythingClient.ExePath() is not null || EverythingSetup.Service(EverythingSetup.UserServiceName).Installed;
        }
        catch (Exception e)
        {
            Log.Error("everything: the user's", e);
            return false;
        }
    }

    /// The embedded Everything runs when EmbeddedEverything.ShouldRun says so and stops when not (the user's own started
    /// meanwhile, a switch went off). A few window look-ups when nothing changes. The UI thread's.
    public void SyncEverything()
    {
        if (!everythingLive || Quitting) return;
        var s = Settings.Current;
        bool want = embedded.Available && EmbeddedEverything.ShouldRun(s.FilesInRoot, s.EmbeddedEverything, Everything.UserRunning, everythingForce);
        // a start asked for counts as running: switched off before it shows, it is stopped after it
        bool running = embedded.Running || embedded.Starting || everythingStarts > 0;
        GuardEverything(want);
        if (everythingStopping) return;
        if (want && !running)
        {
            if (DateTime.UtcNow < everythingNotBefore) return; // a sign-in start: FirstSyncEverything looks again
            StartingEverything();
            _ = StartStep(() => embedded.Start(everythingForce), WatchIndex);
        }
        else if (want && everythingStarts == 0) WatchIndex(); // running already (left by the Bloom before this one): its index is looked at once
        else if (!want && running)
        {
            everythingStopping = true;
            everythingWatch?.Stop();
            everythingWatch = null;
            _ = EverythingStep(() => embedded.Stop(EverythingStopWait), () => FinishStop(true), () => FinishStop(false));
        }
    }

    private void FinishStop(bool stopped)
    {
        everythingStopping = false;
        if (stopped) StoppedEverything();
        else
        {
            EmbeddedEverything.RaiseChanged();
            Window.FileIndexChanged(ready: false);
        }
        // Switched back on while saving the index: the old process was still there then.
        // Start its replacement now, not after the next guard tick.
        if (everythingGuard is not null) SyncEverything();
    }

    /// While the embedded one is wanted, a look every EverythingGuardEvery: stopped once the user's own Everything runs,
    /// started again when it ended without being asked (not after a start that failed: the next summon tries that) or
    /// stopped answering (EmbeddedEverything.RestartIfStuck).
    private void GuardEverything(bool wanted)
    {
        if (!wanted)
        {
            everythingGuard?.Stop();
            everythingGuard = null;
            return;
        }
        if (everythingGuard is not null) return;
        everythingGuard = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = EverythingGuardEvery };
        everythingGuard.Tick += (_, _) =>
        {
            bool running = embedded.Running;
            if (running ? Everything.UserRunning : !everythingFailed && DateTime.UtcNow >= everythingNotBefore) SyncEverything();
            // stuck (its window answers nothing: no file search, no window), or the user folder though a service is there
            // now (it came up after the embedded one): started again
            else if (running)
            {
                bool indexed = EverythingIndexed;
                _ = EverythingStep(() => embedded.RestartIfStuck(everythingForce, indexed) || !embedded.ServiceMode && embedded.FollowService(everythingForce), StartedAgain, static () => { });
            }
        };
        everythingGuard.Start();
    }

    private void StartedAgain()
    {
        StoppedEverything();
        WatchIndex();
    }

    private void StartingEverything()
    {
        if (!everythingFailed) return;
        everythingFailed = false;
        EmbeddedEverything.RaiseChanged();
    }

    /// A start that did not come up (the exe missing or not Bloom's, its copy or the go-between failed, or it ended
    /// within 30 s): the line says so.
    private void FailedEverything()
    {
        everythingFailed = true;
        EmbeddedEverything.RaiseChanged();
        Window.FileIndexChanged(ready: false);
    }

    /// `step` after the ones before it, off the UI thread; `then` on the UI thread when it succeeded, else `failed`.
    private Task EverythingStep(Func<bool> step, Action then, Action? failed = null)
    {
        var next = everythingTail.ContinueWith(_ =>
        {
            bool ok;
            try
            {
                ok = step();
            }
            catch (Exception e)
            {
                Log.Error("everything", e);
                ok = false;
            }
            if (ok) ui.BeginInvoke(then);
            else ui.BeginInvoke(failed ?? EmbeddedEverything.RaiseChanged);
        }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        everythingTail = next;
        return next;
    }

    /// A step that starts the embedded one (EverythingStep), counted until it is done.
    private Task StartStep(Func<bool> start, Action then)
    {
        everythingStarts++;
        Window.FileIndexChanged(ready: false);
        return EverythingStep(start, () =>
        {
            everythingStarts--;
            then();
        }, () =>
        {
            everythingStarts--;
            FailedEverything();
        });
    }

    private void StoppedEverything()
    {
        everythingWatch?.Stop();
        everythingWatch = null;
        indexedStart = -1;
        EmbeddedEverything.RaiseChanged();
        Window.FileIndexChanged(ready: false);
    }

    /// Until the running embedded one finds a file it indexes (EmbeddedEverything.Probe), looked at now (one left
    /// running by the Bloom before this one has its index) and every 2 s; then its line says so and the card shows
    /// once. Given up when it ended (a failed start), and after 15 minutes: an index of
    /// NTFS volumes through the service then starts again on the user folder (FoldersOnly).
    private void WatchIndex()
    {
        if (!everythingLive || Quitting || everythingStopping) return;
        if (EverythingIndexed || everythingWatch is not null) return; // nothing moved
        EmbeddedEverything.RaiseChanged();
        var elapsed = Stopwatch.StartNew();
        string probe = EmbeddedEverything.Probe(embedded.ServiceMode, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        bool asking = false;
        var watch = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromSeconds(2) };
        EventHandler look = async (_, _) =>
        {
            if (asking) return;
            asking = true;
            try
            {
                var waited = elapsed.Elapsed;
                // not started by this Bloom: the one before left it running, and it may still have been saving its index to end
                bool left = embedded.Starts == 0;
                bool ended = !embedded.Running && (left || waited > TimeSpan.FromSeconds(30));
                if (ended || waited > TimeSpan.FromMinutes(15))
                {
                    watch.Stop();
                    if (everythingWatch != watch) return;
                    everythingWatch = null;
                    if (ended && left) SyncEverything(); // no failed start: one of its own now, not at the next summon
                    else if (ended) FailedEverything();
                    else if (embedded.ServiceMode && !embedded.FoldersOnly)
                    {
                        Log.Write("everything: the service index found nothing in 15 minutes, the user folder instead");
                        embedded.FoldersOnly = true;
                        _ = StartStep(() => embedded.Restart(everythingForce), WatchIndex);
                    }
                    else Window.FileIndexChanged(ready: false);
                    return;
                }
                int start = embedded.Starts;
                if (await Everything.Count(probe, own: true) is not > 0 || everythingWatch != watch || start != embedded.Starts) return;
                watch.Stop();
                everythingWatch = null;
                indexedStart = start;
                Log.Write($"everything: indexed after {waited.TotalSeconds:0} s");
                EmbeddedEverything.RaiseChanged();
                Window.FileIndexChanged(ready: true);
                ShowEverythingCard();
            }
            finally
            {
                asking = false;
            }
        };
        watch.Tick += look;
        everythingWatch = watch;
        watch.Start();
        Window.FileIndexChanged(ready: false);
        look(watch, EventArgs.Empty);
    }

    /// The one card after the first index: Everything now finds the files, with 끄기, its license and
    /// '모든 드라이브 빠르게 찾기' while offered. Kept for another time when no card can show now (a full-screen app in front).
    private void ShowEverythingCard()
    {
        if (Settings.Current.EverythingCardShown) return;
        var (title, detail, buttons) = EverythingCard(AllDrivesOffered, embedded.ServiceMode);
        if (!Notices.Done("Everything", title, detail, buttons)) return;
        Settings.Current.EverythingCardShown = true;
        Settings.Save();
    }

    /// The card's words and buttons: one card says it is on and what it finds, and offers '모든 드라이브 빠르게 찾기'
    /// (`allDrives`) when it indexes only the user folder (not `service`).
    internal (string Title, string Detail, List<(string Text, Action Run)> Buttons) EverythingCard(bool allDrives, bool service)
    {
        var buttons = new List<(string Text, Action Run)>
        {
            (Tr("끄기", "Turn Off"), () => SetEmbeddedEverything(false)),
            (Tr("라이선스", "License"), OpenEverythingLicense),
        };
        if (allDrives && !service) buttons.Add((AllDrivesLabel, () => _ = SearchAllDrives(null)));
        string detail = service
            ? Tr("모든 NTFS 드라이브의 파일을 찾습니다.", "Finds files on every NTFS drive.")
            : Tr("사용자 폴더의 파일만 찾습니다.", "Finds files in your user folder only.");
        return (Tr("파일 찾기에 Everything 사용", "File search now uses Everything"), detail, buttons);
    }

    /// '모든 드라이브 빠르게 찾기' as the button names it.
    public static string AllDrivesLabel => Tr("모든 드라이브 빠르게 찾기", "Fast Search on All Drives");

    /// '모든 드라이브 빠르게 찾기' is offered (EmbeddedEverything.OfferAllDrives): an account that can approve as
    /// administrator, the embedded one switched on with no Everything of the user's running, and Bloom's service not
    /// running (not installed yet, or stopped).
    public bool AllDrivesOffered => AllDrivesForQa ?? (everythingLive && EmbeddedEverything.OfferAllDrives(ElevatedWinKey.Offered, EverythingSetup.Service(), embedded.Available, Settings.Current.EmbeddedEverything, Everything.UserRunning));

    /// QA (`--qa-set everything`): the button shown or not whatever this PC has.
    internal bool? AllDrivesForQa;

    /// The card's and the line's 끄기 / 켜기: saved, and the embedded one follows (Settings.Saved).
    public void SetEmbeddedEverything(bool on)
    {
        Settings.Current.EmbeddedEverything = on;
        Settings.Save();
        EmbeddedEverything.RaiseChanged();
    }

    public static void OpenEverythingLicense() => Launch.Open(Path.Combine(Paths.AppDir, "Everything", "License.txt"));

    /// '모든 드라이브 빠르게 찾기': the elevated helper copies the exe to Program Files and installs Bloom's service from it
    /// (one UAC prompt); a running embedded one then starts again reading every fixed NTFS drive through the service.
    public async Task SearchAllDrives(Window? owner)
    {
        var r = await ElevatedWinKey.RunElevated(EverythingSetup.InstallArg);
        if (r == ElevatedWinKey.Elevated.Declined) return;
        if (r == ElevatedWinKey.Elevated.Failed)
        {
            ConfirmWindow.Tell(owner, Tr("모든 드라이브 빠르게 찾기 실패", "Fast Search on All Drives Failed"), Tr("Everything 서비스를 설치하지 못했습니다. 다시 시도하세요.", "Could not install the Everything service. Try again."));
            EmbeddedEverything.RaiseChanged();
            return;
        }
        StoppedEverything();
        embedded.FoldersOnly = false;
        if (embedded.Running) await StartStep(() => embedded.Restart(everythingForce), WatchIndex);
        else SyncEverything();
    }

    /// The Everything window with `query` (empty: as it was left): the user's Everything when it runs, else the embedded
    /// one (started for it when it may run), shown on the launcher's screen, else an Everything the user installed but
    /// isn't running. None: 설정 › 런처, where its line switches it on.
    public void OpenEverything(string query) => OpenEverything(query, Win32.MonitorFromWindow(Window.Handle, Win32.MONITOR_DEFAULTTONEAREST));

    /// The same, the embedded one's window shown on `screen`.
    internal void OpenEverything(string query, IntPtr screen)
    {
        query = query.Trim();
        Win32.AllowSetForegroundWindow(-1); // the Everything that shows the window may come forward
        var s = Settings.Current;
        bool ownFirst = everythingForce != EmbeddedEverything.Force.None && embedded.Running;
        bool user = !ownFirst && Everything.UserRunning;
        if (!user && everythingLive && embedded.Available && (embedded.Running || EmbeddedEverything.ShouldRun(s.FilesInRoot, s.EmbeddedEverything, false, everythingForce)))
        {
            StartingEverything();
            bool indexed = EverythingIndexed;
            _ = StartStep(() => embedded.Open(query, everythingForce, indexed), () =>
            {
                PlaceEverythingWindow(screen);
                WatchIndex();
            });
            return;
        }
        // the one that answers instead (its program and instance from one look), else the user's from the registry and the
        // disk, and the go-between, off the UI thread
        _ = Task.Run(() =>
        {
            if (EverythingClient.Answering() is { } answering) EmbeddedEverything.Detached(answering.Exe, EmbeddedEverything.UserSearchArgs(answering.Instance, query));
            else if (EverythingClient.ExePath() is { } exe) EmbeddedEverything.Detached(exe, EmbeddedEverything.UserSearchArgs(null, query));
            else ui.BeginInvoke(() => OpenSettings("launcher"));
        });
    }

    /// The files view's 'Everything 실행 안 됨' message: what it says under the title and what Enter does. The embedded one
    /// on and wanted: why it doesn't answer yet (EverythingLine), Enter tries again. Else the user's installed Everything
    /// started, or the embedded one switched on, or 설정 › 런처 with the reason.
    internal (string? Hint, Action Run) EverythingNotRunning()
    {
        var s = Settings.Current;
        bool embeddedHere = everythingLive && embedded.Available;
        if (embeddedHere && s.EmbeddedEverything && s.FilesInRoot) return (EverythingLine() + ".", SyncEverythingNow);
        if (EverythingClient.ExePath() is { } exe) return (null, () => Launch.Open(exe, "-startup"));
        if (embeddedHere && s.FilesInRoot) return (null, () => SetEmbeddedEverything(true));
        if (!everythingLive) return (null, static () => { });
        return (EverythingLine() + ".", () => OpenSettings("launcher"));
    }

    /// Asked for by hand: the sign-in wait for the user's own Everything (FirstSyncEverything) is over.
    private void SyncEverythingNow()
    {
        everythingNotBefore = default;
        SyncEverything();
    }

    /// The embedded one's search window, once it shows (up to 3 s), moved onto `screen` when it opened on another one.
    private void PlaceEverythingWindow(IntPtr screen)
    {
        var elapsed = Stopwatch.StartNew();
        var look = new DispatcherTimer(DispatcherPriority.Normal, ui) { Interval = TimeSpan.FromMilliseconds(100) };
        look.Tick += (_, _) =>
        {
            IntPtr w = Win32.FindWindow(EmbeddedEverything.SearchClass(embedded.Instance), null);
            if (w == IntPtr.Zero || !Win32.IsWindowVisible(w) || Win32.IsIconic(w)) // minimized: its place is not known until it is restored
            {
                if (elapsed.Elapsed > TimeSpan.FromSeconds(3)) look.Stop();
                return;
            }
            look.Stop();
            if (Win32.MonitorFromWindow(w, Win32.MONITOR_DEFAULTTONEAREST) == screen || !Win32.GetWindowRect(w, out var r)) return;
            var info = new Win32.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Win32.MONITORINFO>() };
            if (!Win32.GetMonitorInfo(screen, ref info)) return;
            var work = info.rcWork;
            int width = Math.Min(r.Right - r.Left, work.Right - work.Left), height = Math.Min(r.Bottom - r.Top, work.Bottom - work.Top);
            Win32.SetWindowPos(w, IntPtr.Zero, work.Left + ((work.Right - work.Left - width) / 2), work.Top + ((work.Bottom - work.Top - height) / 2), width, height, Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
        };
        look.Start();
    }

    /// The line under 설정 › 런처 › Everything: which Everything finds the files and how many it holds (the last count;
    /// RefreshEverythingCount asks again), or why none runs.
    public string EverythingLine()
    {
        var s = Settings.Current;
        string files = everythingFiles is { } n ? Tr($", 파일 {n:N0}개", $", {n:N0} files") : "";
        bool own = embedded.Running && (everythingForce != EmbeddedEverything.Force.None || !Everything.UserRunning);
        if (Everything.UserRunning && !own) return Tr("설치된 Everything 사용 중", "Using your installed Everything") + files;
        if (!embedded.Available) return Tr("이 Bloom에는 내장 Everything이 없습니다", "This copy of Bloom has no built-in Everything");
        if (!s.EmbeddedEverything) return s.FilesInRoot ? Tr("꺼짐, 최근 파일에서 찾음", "Off, searches recent files") : Tr("꺼짐", "Off");
        if (!s.FilesInRoot) return Tr("파일도 함께 찾기가 꺼져 있어 쉬는 중", "Paused while Include Files in Search is off");
        if (!own) return everythingFailed ? Tr("내장 Everything을 시작하지 못함", "Built-in Everything could not start") : Tr("내장 Everything 시작 중", "Built-in Everything starting");
        if (!EverythingIndexed) return Tr("내장 Everything 색인 중", "Built-in Everything indexing");
        return Tr("내장 Everything 실행 중", "Built-in Everything running") + files + (embedded.ServiceMode ? "" : Tr(", 사용자 폴더만", ", user folder only"));
    }

    /// The answering Everything's file count asked again (not more than once in 10 s: the number moves with every file
    /// written, and the line follows each move); its line follows when the number moved.
    public async void RefreshEverythingCount()
    {
        if (!everythingLive || DateTime.UtcNow - everythingCounted < TimeSpan.FromSeconds(10)) return;
        everythingCounted = DateTime.UtcNow;
        int? n = await Everything.Count("file:");
        if (!everythingLive || Quitting || n == everythingFiles) return;
        everythingFiles = n;
        EmbeddedEverything.RaiseChanged();
    }

    /// QA (`--qa-set everything`): the embedded one as in an ordinary run (a picture run starts none), its state read.
    internal void StartEverythingForQa() => StartEverything();

    internal bool EverythingIndexedForQa => EverythingIndexed;

    /// File rows come from an Everything now: one answers, and the embedded one, when it is the one asked, has built its
    /// index (until then the root shows recent files).
    public bool EverythingReady => Everything.Running && (EverythingIndexed || !Everything.OwnAnswers);

    /// Only while a start or an index check is still due to answer. A failed or timed-out start must not leave a spinner.
    internal string? FileIndexProgress => (everythingStarts > 0 || everythingWatch is not null) && !EverythingReady ? EverythingLine() : null;

    internal EmbeddedEverything EmbeddedForQa => embedded;

    /// A quit, a restart, the reset and the uninstall: the embedded Everything saves its index and ends with Bloom.
    private void StopEverything()
    {
        everythingWatch?.Stop();
        everythingWatch = null;
        everythingGuard?.Stop();
        everythingGuard = null;
        if (!everythingLive) return;
        everythingLive = false;
        if (!embedded.Stop(EverythingStopWait, forGood: true)) Log.Write("everything: still running at quit"); // also one still starting
    }
}
