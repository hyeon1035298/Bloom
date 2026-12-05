using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using Bloom.Core;
using Bloom.Native;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set everything` (with BLOOM_EVERYTHING=embedded or folders in a dev copy): the embedded Everything started as
/// in an ordinary run beside the user's own, a file made before the start and one made after the index found from the
/// launcher, the file row's Ctrl+K menu, the 'everything' row, its switch turned off and on again, and the settings line
/// and the card in both styles. everything.txt says how long the index took, the processes' memory and the embedded
/// one's parent; the quit after the set stops it.
/// `--qa-set everything-window`: the search window opened as the row and the Ctrl+K action open it, on the monitor
/// above the main one, and pictured there (everything-window.txt). It is Everything's own window and comes to the
/// front, so this set is started by a tool that keeps the user's window in front, and opens nothing once a key or the
/// mouse moved after its start.
internal static partial class Captures
{
    /// The settings window opens only after this long without a key or the mouse.
    private static readonly TimeSpan EverythingQuietInput = TimeSpan.FromSeconds(15);

    private static async Task EverythingScreens(Host host, Launcher w, string dir)
    {
        string l = Lang.Code;
        var log = new StringBuilder();
        var s = Settings.Current;
        string style = s.UiStyle;
        var embedded = host.EmbeddedForQa;
        Notices.Quiet = true; // the card the first index brings stays off screen
        Notices.QaResults = new();
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string name = "bloom-everything-smoke-" + Guid.NewGuid().ToString("N")[..8], later = name + "-later";
        string file = Path.Combine(home, name + ".txt"), laterFile = Path.Combine(home, later + ".txt");
        File.WriteAllText(file, "Bloom embedded Everything smoke run\r\n"); // before the start: the first index holds it
        if (!File.Exists(embedded.Ini)) // its search window first shows on the monitor above, not on the user's
        {
            Directory.CreateDirectory(Path.GetDirectoryName(embedded.Ini)!);
            File.WriteAllText(embedded.Ini, "[Everything]\r\nwindow_x=880\r\nwindow_y=-1100\r\nwindow_wide=800\r\nwindow_high=600\r\nmaximized=0\r\n");
        }
        try
        {
            log.AppendLine($"front at the start: a window of this run {FrontIsOurs()}");
            log.AppendLine($"instance {embedded.Instance}, 파일도 함께 찾기 {s.FilesInRoot}, its switch {s.EmbeddedEverything}, user's Everything running {host.Everything.UserRunning}, embedded running before {embedded.Running}");
            var clock = Stopwatch.StartNew();
            host.StartEverythingForQa();
            bool indexed = await Until(() => host.EverythingIndexedForQa, 300_000);
            log.AppendLine($"indexed {indexed} after {clock.Elapsed.TotalSeconds:0.0} s, service mode {embedded.ServiceMode}, card shown {s.EverythingCardShown}, cards raised {EverythingCards()}");
            log.AppendLine("line: " + host.EverythingLine());
            EverythingProcess(embedded.Instance, log);
            log.AppendLine($"own Everything holds {await host.Everything.Count("", own: true)} items, {await host.Everything.Count("file:", own: true)} files; counts '{name}': {await host.Everything.Count(name, own: true)}, first asked answers own {host.Everything.OwnAnswers}");

            await Shot(w, dir, $"{l}-e1-root-file", Mode.Root, name, 1500);
            var ids = w.ResultIdsForQa();
            log.AppendLine("root rows: " + string.Join(" | ", ids));
            int at = ids.IndexOf("file:" + file.ToLowerInvariant()), from = w.Selected is { } sel ? ids.IndexOf(sel.Id) : 0;
            if (at >= 0)
            {
                w.MoveForQa(at - from);
                await Task.Delay(200);
                if (w.Selected is { } row) log.AppendLine("file row actions: " + string.Join(" | ", w.ActionsFor(row).ConvertAll(a => a.Title)));
                w.OpenActions();
                await Snap(w, dir, $"{l}-e2-file-actions");
                w.CloseActionsForQa();
            }

            // a file made now, after the index: how soon the embedded one holds it, then the launcher's row for it
            clock.Restart();
            File.WriteAllText(laterFile, "made after the index\r\n");
            bool held = false;
            while (!held && clock.Elapsed < TimeSpan.FromSeconds(60))
            {
                held = await host.Everything.Count(later, own: true) is > 0;
                if (!held) await Task.Delay(100);
            }
            log.AppendLine($"a file made after the index: held {held} after {clock.Elapsed.TotalSeconds:0.0} s");
            await Shot(w, dir, $"{l}-e1b-root-new-file", Mode.Root, later, 1500);
            log.AppendLine("its root row: " + w.ResultIdsForQa().Contains("file:" + laterFile.ToLowerInvariant()) + " (" + string.Join(" | ", w.ResultIdsForQa()) + ")");

            foreach (var (typed, n) in new[] { ("everything", 3), ("에브리띵", 4) })
            {
                await Shot(w, dir, $"{l}-e{n}-command-row", Mode.Root, typed, 900);
                log.AppendLine($"'{typed}' rows: " + string.Join(" | ", w.ResultIdsForQa()));
            }

            // its switch off: the process ends; on again: back from its saved index, and no second card
            clock.Restart();
            host.SetEmbeddedEverything(false);
            bool gone = await Until(() => !embedded.Running, 20_000);
            log.AppendLine($"switched off: gone {gone} after {clock.Elapsed.TotalSeconds:0.0} s, line: {host.EverythingLine()}");
            await Until(() => !host.EverythingIndexedForQa, 5000); // the stop told to the host before the next start
            clock.Restart();
            host.SetEmbeddedEverything(true);
            bool back = await Until(() => host.EverythingIndexedForQa && embedded.Running, 300_000);
            log.AppendLine($"switched on again: indexed {back} after {clock.Elapsed.TotalSeconds:0.0} s, cards raised {EverythingCards()}, line: {host.EverythingLine()}");
            EverythingProcess(embedded.Instance, log);

            host.AllDrivesForQa = true; // the button as an account that can approve sees it
            foreach (string key in new[] { UiStyle.DefaultKey, UiStyle.DewKey })
            {
                // the settings window's search box takes the keyboard when it loads, and a run started from the app in
                // front may come to the front with it: the window is one that is never activated and opens only while
                // nobody types; whether it came to the front all the same is written down
                if (!await QuietInput())
                {
                    log.AppendLine($"settings ({key}): keys or the mouse in use for 5 minutes, not opened");
                    continue;
                }
                IntPtr front = Win32.GetForegroundWindow();
                s.UiStyle = key;
                UiStyle.RaiseChanged();
                var sw = new SettingsWindow(host) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false, Height = 900 };
                NoActivate(sw);
                sw.Show();
                bool shown = TookFront(front);
                sw.Filter("Everything");
                bool took = false;
                for (int t = 0; t < 1500; t += 100) // the line's count asked and drawn
                {
                    took |= TookFront(front);
                    await Task.Delay(100);
                }
                await SaveSettings(sw, Path.Combine(dir, $"{l}-{key}-e5-settings.png"));
                sw.Close();
                log.AppendLine($"settings ({key}): took the front when shown {shown}, while open {took}, after it closed {TookFront(front)}");
                var nw = new NoticeWindow { Offscreen = true };
                var (title, detail, buttons) = host.EverythingCard(true, embedded.ServiceMode);
                nw.Add(new Notice("done", "Everything", title, detail, Buttons: buttons));
                await Task.Delay(400);
                await nw.Dispatcher.InvokeAsync(() => nw.Capture(Path.Combine(dir, $"{l}-{key}-e6-card.png")), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                nw.Close();
            }
            host.AllDrivesForQa = null;
            s.UiStyle = style;
            UiStyle.RaiseChanged();
            log.AppendLine("line in 설정: " + host.EverythingLine());
            using var me = Process.GetCurrentProcess();
            log.AppendLine($"this Bloom {Environment.ProcessId}: private {me.PrivateMemorySize64 / 1048576.0:0.0} MB, working set {me.WorkingSet64 / 1048576.0:0.0} MB");
            EverythingProcess(embedded.Instance, log);
        }
        finally
        {
            File.Delete(file);
            File.Delete(laterFile);
            s.UiStyle = style;
            UiStyle.RaiseChanged();
            Notices.QaResults = null;
            File.WriteAllText(Path.Combine(dir, "everything.txt"), log.ToString());
        }
    }

    private static async Task EverythingWindows(Host host, Launcher w, string dir)
    {
        string l = Lang.Code;
        var log = new StringBuilder();
        var embedded = host.EmbeddedForQa;
        Notices.Quiet = true;
        if (!File.Exists(embedded.Ini)) // its search window first shows on the monitor above, not on the user's
        {
            Directory.CreateDirectory(Path.GetDirectoryName(embedded.Ini)!);
            File.WriteAllText(embedded.Ini, "[Everything]\r\nwindow_x=880\r\nwindow_y=-1100\r\nwindow_wide=800\r\nwindow_high=600\r\nmaximized=0\r\n");
        }
        try
        {
            var clock = Stopwatch.StartNew();
            host.StartEverythingForQa();
            bool indexed = await Until(() => host.EverythingIndexedForQa, 120_000);
            log.AppendLine($"instance {embedded.Instance}, indexed {indexed} after {clock.Elapsed.TotalSeconds:0.0} s, service mode {embedded.ServiceMode}");
            // the window as the 'everything' row opens it (as it was left), then as Ctrl+K's action does (the typed text)
            await EverythingWindowAbove(host, embedded.Instance, "", dir, $"{l}-e7-window-row", log);
            await EverythingWindowAbove(host, embedded.Instance, "bloom-everything-window", dir, $"{l}-e8-window-typed", log);
            for (IntPtr win; (win = Win32.FindWindow(EmbeddedEverything.SearchClass(embedded.Instance), null)) != IntPtr.Zero && Win32.IsWindowVisible(win);)
            {
                Win32.PostMessage(win, 0x0010 /* WM_CLOSE */, IntPtr.Zero, IntPtr.Zero); // the process stays, as after the user closes it
                await Task.Delay(300);
            }
        }
        finally
        {
            File.WriteAllText(Path.Combine(dir, "everything-window.txt"), log.ToString());
        }
    }

    /// How many times the card after the first index was raised in this run.
    private static int EverythingCards() => Notices.QaResults?.Count(r => r.Contains("Everything", StringComparison.Ordinal)) ?? 0;

    /// The embedded one's process: its file, memory and parent (the short-lived Bloom that started it, gone by now).
    private static void EverythingProcess(string instance, StringBuilder log)
    {
        IntPtr tray = Win32.FindWindow(EmbeddedEverything.NotifyClass(instance), null);
        if (tray == IntPtr.Zero || Win32.GetWindowThreadProcessId(tray, out uint pid) == 0)
        {
            log.AppendLine("embedded process: no window");
            return;
        }
        using var p = Process.GetProcessById((int)pid);
        p.Refresh();
        string parent = "unknown";
        if (NtQueryInformationProcess(p.SafeHandle.DangerousGetHandle(), 0, out var info, Marshal.SizeOf<ProcessBasic>(), out _) == 0)
        {
            int ppid = checked((int)info.Parent);
            try
            {
                using var pp = Process.GetProcessById(ppid);
                parent = $"{ppid} {pp.ProcessName}";
            }
            catch (ArgumentException)
            {
                parent = $"{ppid} (ended)";
            }
        }
        log.AppendLine($"embedded process {pid}: {p.MainModule?.FileName}, private {p.PrivateMemorySize64 / 1048576.0:0.0} MB, working set {p.WorkingSet64 / 1048576.0:0.0} MB, parent {parent}, this Bloom {Environment.ProcessId}");
    }

    /// The search window opened with `query` on the monitor above and pictured there. It is Everything's own window and
    /// comes to the front: opened only while no key or mouse moved since this run started (the tool that started the
    /// run keeps the user's window in front until then), else not opened.
    private static async Task EverythingWindowAbove(Host host, string instance, string query, string dir, string name, StringBuilder log)
    {
        IntPtr screen = Win32.MonitorFromPoint(new Win32.POINT { X = 1280, Y = -720 }, 0);
        if (screen == IntPtr.Zero)
        {
            log.AppendLine($"window '{query}': no monitor above, not opened");
            return;
        }
        using (var me = Process.GetCurrentProcess())
        {
            if (MemoryTrim.InputIdle() < DateTime.Now - me.StartTime)
            {
                log.AppendLine($"window '{query}': a key or the mouse moved since the run started, not opened");
                return;
            }
        }
        IntPtr front = Win32.GetForegroundWindow();
        var clock = Stopwatch.StartNew();
        host.OpenEverything(query, screen);
        IntPtr win = IntPtr.Zero;
        bool placed = await Until(() =>
        {
            win = Win32.FindWindow(EmbeddedEverything.SearchClass(instance), null);
            return win != IntPtr.Zero && Win32.IsWindowVisible(win) && Win32.MonitorFromWindow(win, Win32.MONITOR_DEFAULTTONEAREST) == screen;
        }, 8000);
        if (win == IntPtr.Zero)
        {
            log.AppendLine($"window '{query}': did not open");
            return;
        }
        var title = new StringBuilder(256);
        bool wanted = await Until(() =>
        {
            title.Clear();
            _ = Win32.GetWindowText(win, title, title.Capacity);
            return query.Length == 0 || title.ToString().Contains(query, StringComparison.Ordinal);
        }, 3000);
        bool took = false;
        for (int i = 0; i < 15; i++) // read only: the tool that started the run hands the front back
        {
            took |= Win32.GetForegroundWindow() == win;
            await Task.Delay(100);
        }
        log.AppendLine($"window '{query}': shown after {clock.Elapsed.TotalSeconds:0.0} s, on the monitor above {placed}, title '{title}' (the query in it {wanted}), came to the front {took}, the window before it in front again {Win32.GetForegroundWindow() == front}");
        await Task.Delay(1200); // its results drawn
        Win32.GetWindowRect(win, out var r);
        log.AppendLine($"window '{query}': {r.Left},{r.Top} to {r.Right},{r.Bottom}");
        Save(PrintedWindow(win), Path.Combine(dir, name + ".png"));
    }

    /// No key or mouse moved for EverythingQuietInput (waited for up to 5 minutes; false: never).
    private static Task<bool> QuietInput() => Until(() => MemoryTrim.InputIdle() >= EverythingQuietInput, 300_000);

    /// The window in front is one of this process.
    private static bool FrontIsOurs() =>
        Win32.GetForegroundWindow() is var now && now != IntPtr.Zero && Win32.GetWindowThreadProcessId(now, out uint pid) != 0 && pid == (uint)Environment.ProcessId;

    /// A window of this process is in front in place of `front` (read only).
    private static bool TookFront(IntPtr front) => Win32.GetForegroundWindow() != front && FrontIsOurs();

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessBasic
    {
        public IntPtr ExitStatus, Peb, Affinity, BasePriority, Id, Parent;
    }

    [DllImport("ntdll.dll")] private static extern int NtQueryInformationProcess(IntPtr process, int infoClass, out ProcessBasic info, int size, out int returned);
}
