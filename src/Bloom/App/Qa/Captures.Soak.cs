using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Native;
using Bloom.Ocr;
using Bloom.Search;
using Bloom.Ui;
using Bloom.Ui.Board;

namespace Bloom.App;

internal static partial class Captures
{
    /// --demo --data <copy> --no-hook --no-tray --capture <dir> --qa-set soak. One process throughout.
    /// BLOOM_QA_SOAK_ROUNDS shortens the run. BLOOM_QA_SOAK_REST=last rests only at the end, =none never.
    private static async Task Soak(Host host, Launcher w, string dir)
    {
        if (!Demo.On || !Paths.IsDev || !host.Opt.NoHook || !host.Opt.NoTray)
            throw new InvalidOperationException("Soak needs --demo --data <copy> --no-hook --no-tray.");
        int rounds = int.TryParse(Environment.GetEnvironmentVariable("BLOOM_QA_SOAK_ROUNDS"), out int n) ? Math.Clamp(n, 1, 50) : 50;
        string? rest = Environment.GetEnvironmentVariable("BLOOM_QA_SOAK_REST");
        int seconds = int.TryParse(Environment.GetEnvironmentVariable("BLOOM_QA_SOAK_BUDGET"), out int given) ? given : 0;
        using var me = Process.GetCurrentProcess();
        using var log = new StreamWriter(Path.Combine(dir, "soak.tsv")) { AutoFlush = true };
        log.WriteLine("round\tphase\tseconds\tprivate\tws\tmanaged\tcommitted\thandles\tgdi\tuser\tthreads\ttimers\tpool\tgen2\tcpu_ms\twindows\treveals\tpages\tstyle\ttheme");
        var clock = Stopwatch.StartNew();
        var openings = new List<double>();
        var windows = new List<WeakReference<Window>>();
        async Task Open()
        {
            var revealed = new TaskCompletionSource<double>(TaskCreationOptions.RunContinuationsAsynchronously);
            void Opened(SummonTrace.Result r) => revealed.TrySetResult(r.Total);
            SummonTrace.Finished += Opened;
            try
            {
                w.Summon();
                openings.Add(await revealed.Task.WaitAsync(TimeSpan.FromSeconds(4)));
            }
            finally { SummonTrace.Finished -= Opened; }
        }
        int pages = 0;
        void Sample(int round, string phase)
        {
            me.Refresh();
            var h = Win32.Holdings();
            var gc = GC.GetGCMemoryInfo();
            log.WriteLine(FormattableString.Invariant($"{round}\t{phase}\t{clock.Elapsed.TotalSeconds:F3}\t{h.Private}\t{me.WorkingSet64}\t{GC.GetTotalMemory(false)}\t{gc.TotalCommittedBytes}\t{h.Handles}\t{h.Gdi}\t{h.User}\t{me.Threads.Count}\t{System.Threading.Timer.ActiveCount}\t{System.Threading.ThreadPool.ThreadCount}\t{GC.CollectionCount(2)}\t{me.TotalProcessorTime.TotalMilliseconds:F2}\t{Application.Current.Windows.Count}\t{openings.Count}\t{pages}\t{UiStyle.Key}\t{Settings.Current.Theme}"));
        }

        var talk = LogThread("qa-soak");
        host.Chats.Threads.Insert(0, talk);
        host.SetupForQa = SetupSamples.Make(SetupState.Ready);
        string board = host.Boards.Create(talk.Title).Id;
        await host.Boards.CloseAsync(board);
        BoardWindow.OffScreenForQa = true;
        w.Dismiss();
        try
        {
            Sample(0, "start");
            for (int i = 1; i <= rounds; i++)
            {
                if (seconds > 0 && clock.Elapsed.TotalSeconds > seconds) throw new TimeoutException("Run a shorter series.");
                pages = await SoakRound(host, w, talk, board, i, Open, windows);
                Sample(i, "hidden");
                if (i != rounds && (rest == "last" || i is not (1 or 5 or 20))) continue;
                if (rest != "none")
                {
                    await SoakRest(w.Dispatcher, dir, i);
                    Sample(i, "rest");
                }
                // Separate from the ordinary curve: distinguish unreachable objects from things still held.
                if (Environment.GetEnvironmentVariable("BLOOM_QA_SOAK_GC") == "1")
                {
                    GC.Collect(2, GCCollectionMode.Aggressive, true, true);
                    GC.WaitForPendingFinalizers();
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    GC.Collect(2, GCCollectionMode.Aggressive, true, true);
                    Sample(i, "gc");
                    File.AppendAllLines(Path.Combine(dir, "alive.tsv"), windows
                        .Select(weak => weak.TryGetTarget(out var window) ? window.GetType().Name : null)
                        .OfType<string>().GroupBy(name => name).Select(group => $"{i}\t{group.Key}\t{group.Count()}"));
                }
            }
            File.WriteAllLines(Path.Combine(dir, "reveals.txt"), openings.Select(x => FormattableString.Invariant($"{x:F3}")));
            if (Environment.GetEnvironmentVariable("BLOOM_QA_SOAK_INSPECT") == "1")
            {
                File.WriteAllText(Path.Combine(dir, "inspect.txt"), FormattableString.Invariant($"{Environment.ProcessId}"));
                for (int i = 0; i < 200 && !File.Exists(Path.Combine(dir, "done.txt")); i++) await Task.Delay(100);
            }
        }
        finally
        {
            BoardWindow.CloseAll();
        }
    }

    // Timer.ActiveCount misses WPF timers. Watch the ones still scheduled at hide without starting any of them.
    private static async Task SoakRest(Dispatcher ui, string dir, int round)
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        var active = typeof(Dispatcher).GetField("_timers", Hidden)?.GetValue(ui) as IEnumerable<DispatcherTimer>;
        // Keep neither a stopped timer nor the parts its handlers used to update alive during the rest.
        static Func<string> Watch(DispatcherTimer timer)
        {
            var action = typeof(DispatcherTimer).GetField("Tick", Hidden)?.GetValue(timer) as Delegate;
            string name = $"{action?.Method.DeclaringType?.Name}.{action?.Method.Name}";
            var weak = new WeakReference<DispatcherTimer>(timer);
            var interval = timer.Interval;
            int ticks = 0;
            void Tick(object? sender, EventArgs e) => ticks++;
            timer.Tick += Tick;
            return () =>
            {
                if (weak.TryGetTarget(out var left)) left.Tick -= Tick;
                return $"{interval}\t{ticks}\t{left?.IsEnabled == true}\t{name}";
            };
        }
        var watched = active?.Select(Watch).ToArray() ?? [];
        await Task.Delay(TimeSpan.FromSeconds(30));
        using var log = File.AppendText(Path.Combine(dir, "timers.tsv"));
        log.WriteLine($"{round}\tscheduled\t{(active is null ? -1 : watched.Length)}");
        foreach (var read in watched) log.WriteLine($"{round}\t{read()}");
    }

    private static async Task<int> SoakRound(Host host, Launcher w, ChatThread talk, string board, int round, Func<Task> open,
        List<WeakReference<Window>> windows)
    {
        for (int i = 0; i < 19; i++)
        {
            await open();
            if (i < 3)
                foreach (string query in new[] { "n", "no", "not", "note", "notes" }) w.Go(Mode.Root, query);
            w.Dismiss();
        }

        var bw = host.OpenBoard(board) ?? throw new InvalidOperationException("Board did not open.");
        var chat = new ChatWindow(host, talk) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false };
        chat.Show();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        chat.ShowLab();
        var settings = new SettingsWindow(host) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false };
        settings.Show();
        string[] pages = settings.ViewForQa.PageKeysForQa;
        foreach (string page in pages)
        {
            settings.Page(page);
            await Dispatcher.Yield(DispatcherPriority.Loaded);
        }
        // Switch with a different page still on the screen each time.
        settings.Page(pages[(round - 1) % pages.Length]);
        if (round % 2 == 0) ((IStudioOwner)chat).BackToChats();
        using var system = new SystemStage(MadeUpPc.WithAll(), SystemPage.Parts);
        foreach (var page in new[] { SystemPage.Wifi, SystemPage.Bluetooth, SystemPage.Sound, SystemPage.Edit, SystemPage.Parts })
        {
            system.Pages.Show(page);
            await Dispatcher.Yield(DispatcherPriority.Loaded);
        }
        var area = new ScreenRect(0, 0, 264, 158);
        var bar = new RecordBar(new RecordSurface(RecordSurfaceKind.Plain, new Rect(0, 0, 360, 32)), area, Theme.P, false, false);
        var disc = new RecordCountdown(area);
        var pin = new PinWindow(host, new LensShot(area, new byte[area.Width * area.Height * 4], "", DateTime.Now));
        var notice = new NoticeWindow { Offscreen = true };
        bar.Show();
        disc.Show();
        pin.Show();
        notice.Add(SampleDone("Codex", talk.Title, 12));
        await open();
        w.SetPinned(true);
        foreach (var (key, _, _) in ToolDock.Kinds) host.Tools.Open(key);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        foreach (Window window in Application.Current.Windows)
            if (window != w) windows.Add(new(window));
        Settings.Current.Theme = Theme.P.Dark ? "light" : "dark";
        SettingEffects.UiStyle(UiStyle.Key == UiStyle.DefaultKey ? UiStyle.GlassKey : UiStyle.DefaultKey);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        foreach (var tool in host.Tools.WindowsForQa.ToList()) host.Tools.Close(tool);
        w.Dismiss();
        notice.Close();
        pin.Close();
        disc.Close();
        bar.Close();
        settings.Close();
        chat.Close();
        bw.Close();
        return pages.Length;
    }
}
