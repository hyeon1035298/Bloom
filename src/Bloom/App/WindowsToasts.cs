using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Interop;
using System.Windows.Threading;
using Bloom.Core;

namespace Bloom.App;

/// Windows' notification banners as Bloom's cards (설정 > 알림 > Windows 알림). PillTaskbar, in explorer, keeps a banner
/// hidden when a window has asked for that on the primary taskbar window (the property Bloom.ToastCards) and posts it
/// PillTaskbar.ToastBanner (docs/addon-protocol.md 8 in PillTaskbar). Windows only shows a banner when its own settings
/// allow (방해 금지, per-app banners), so a card comes exactly where a banner would have. The notification itself is read
/// from Windows' notification store (wpndatabase.db, read only, through the system's winsqlite3.dll) and stays in
/// Windows' notification center, which a click on the card opens.
internal static partial class WindowsToasts
{
    private const string Prop = "Bloom.ToastCards";
    private const uint WsPopup = 0x80000000;
    private const int WsExToolWindow = 0x80, WsExNoActivate = 0x08000000;
    private static readonly string Store = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\Notifications\wpndatabase.db");
    private static HwndSource? window;
    private static uint bannerMsg, taskbarCreated;
    private static DispatcherTimer? settle;
    private static long seen = -1; // the newest notification already known; -1 until read once
    private static DateTime lastRead; // when the read before this one began (UTC)
    private static int reading;
    private static bool again;
    private static readonly Dictionary<string, string> names = new(StringComparer.OrdinalIgnoreCase);

    /// Host at start and 설정 > 알림 on a change: asks PillTaskbar while 알림 and Windows 알림 are on.
    public static void Apply(Dispatcher ui)
    {
        bool on = Settings.Current.Notices && Settings.Current.NoticeWindows;
        if (on == (window is not null)) return;
        if (!on)
        {
            Unask();
            window?.Dispose();
            window = null;
            return;
        }
        bannerMsg = RegisterWindowMessage("PillTaskbar.ToastBanner");
        taskbarCreated = RegisterWindowMessage("TaskbarCreated");
        // top-level and never shown, not message-only: a new explorer's TaskbarCreated is a broadcast, which a message-only
        // window doesn't get
        window = new HwndSource(new HwndSourceParameters("Bloom.ToastCards") { Width = 0, Height = 0, WindowStyle = unchecked((int)WsPopup), ExtendedWindowStyle = WsExToolWindow | WsExNoActivate });
        window.AddHook(OnMessage);
        // explorer may run below an elevated Bloom
        Native.Win32.ChangeWindowMessageFilterEx(window.Handle, bannerMsg, 1, IntPtr.Zero);
        Native.Win32.ChangeWindowMessageFilterEx(window.Handle, taskbarCreated, 1, IntPtr.Zero);
        settle = new DispatcherTimer(DispatcherPriority.Normal, ui) { Interval = TimeSpan.FromMilliseconds(60) };
        settle.Tick += (_, _) =>
        {
            settle!.Stop();
            _ = Read(retry: true);
        };
        Ask();
        seen = -1;
        _ = Read(retry: false); // the newest one now: older ones never come as cards
    }

    /// Bloom quits: PillTaskbar lets the banners show again.
    public static void Stop() => Unask();

    /// Puts the property on the taskbar window. A new explorer (TaskbarCreated) has a new taskbar window without it.
    private static void Ask()
    {
        if (window is null) return;
        IntPtr taskbar = Native.Win32.FindWindow("Shell_TrayWnd", null);
        if (taskbar != IntPtr.Zero && GetProp(taskbar, Prop) != window.Handle) SetProp(taskbar, Prop, window.Handle);
    }

    private static void Unask()
    {
        if (window is null) return;
        IntPtr taskbar = Native.Win32.FindWindow("Shell_TrayWnd", null);
        if (taskbar != IntPtr.Zero && GetProp(taskbar, Prop) == window.Handle) RemoveProp(taskbar, Prop);
    }

    private static IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != 0 && (uint)msg == taskbarCreated)
        {
            Ask();
            return IntPtr.Zero;
        }
        if (msg != 0 && (uint)msg == bannerMsg)
        {
            handled = true;
            settle?.Stop(); // several come as a banner grows: one read after the last
            settle?.Start();
        }
        return IntPtr.Zero;
    }

    /// The notifications that came since the last read, as cards. One that isn't in the store yet is looked for once more.
    /// A signal while a read runs (a second notification right after the first) reads again after it. UI thread only.
    private static async Task Read(bool retry)
    {
        if (reading == 1)
        {
            again = true;
            return;
        }
        reading = 1;
        try
        {
            long from = seen;
            DateTime now = DateTime.UtcNow;
            TimeSpan within = Window(now - lastRead, BannerTime());
            lastRead = now;
            var (newest, found) = await Task.Run(() => Since(from, within));
            if (newest < 0) return;
            if (seen < 0 || newest > seen) seen = newest;
            if (from < 0) return;
            if (found.Count == 0 && retry)
            {
                await Task.Delay(300);
                (newest, found) = await Task.Run(() => Since(from, within));
                if (newest > seen) seen = newest;
            }
            foreach (var t in found)
                if (!BloomTells(t.Aumid)) Notices.Windows(t.App, t.Title, t.Detail, OpenCenter);
        }
        catch (Exception e)
        {
            Log.Error("windows notices", e);
        }
        finally
        {
            reading = 0;
            if (again)
            {
                again = false;
                _ = Read(retry: true);
            }
        }
    }

    internal sealed record Toast(string Aumid, string App, string Title, string? Detail);

    /// Apps whose news Bloom's own cards already tell (the Claude and Codex apps' Claude Code and Codex turns): their
    /// Windows notifications stay in the notification center only, so one thing never comes as two cards.
    private static readonly string[] Told = { "Claude_pzs8sxrjxfjjc!", "OpenAI.Codex_2p2nqsd0c76g0!" };

    private static bool BloomTells(string aumid)
    {
        var s = Settings.Current;
        if (!(s.NoticeStart || s.NoticeDone || s.NoticeWaiting)) return false;
        foreach (var prefix in Told)
            if (aumid.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// How long after it arrived a notification still comes as a card. One that came without a banner (방해 금지, an app's
    /// banners off, a quiet one) waits in the store, unread, until the next banner's signal: older than this it is left
    /// in the notification center. Not a few seconds: Windows shows the banners held behind one another one at a time,
    /// some seconds late. The time a banner stays up is added to it (Window): a notification that comes while the
    /// banners fill their place is signalled only once one of them leaves.
    internal static readonly TimeSpan Recent = TimeSpan.FromSeconds(45);

    /// How far back a read looks when it begins `sinceLast` after the one before it. A notification held behind a
    /// banner is signalled as that banner leaves, and the banner's own signal was read no longer ago than it stayed
    /// up: only then is `banner` added. After a longer quiet (방해 금지, a game) nothing waited behind a banner, so with
    /// a long banner time set, what came without one still stays in the notification center.
    internal static TimeSpan Window(TimeSpan sinceLast, TimeSpan banner) => sinceLast <= Recent + banner ? Recent + banner : Recent;

    private static (long newest, List<Toast> found) Since(long after, TimeSpan within) => Since(Store, after, DateTime.UtcNow, within);

    /// How long Windows keeps a banner up (its 접근성 setting, 5 seconds to 5 minutes); Windows' usual 5 seconds when it
    /// can't be read.
    private static TimeSpan BannerTime() =>
        TimeSpan.FromSeconds(SystemParametersInfo(SpiGetMessageDuration, 0, out uint seconds, 0) && seconds is > 0 and <= LongestBanner ? seconds : UsualBanner);

    private const uint SpiGetMessageDuration = 0x2016, UsualBanner = 5, LongestBanner = 300;

    /// The newest notification's id in `store`, and the toasts after `after` (none when after is -1) that arrived within
    /// `within` (Recent when not given) before `now`: the newest 4 of them, oldest first.
    internal static (long newest, List<Toast> found) Since(string store, long after, DateTime now, TimeSpan? within = null)
    {
        var found = new List<Toast>();
        long newest = -1;
        long from = (now - (within ?? Recent)).ToFileTimeUtc(); // ArrivalTime is a FILETIME
        bool opened = Native.SystemSqlite.ReadOnly(store, db =>
        {
            Native.SystemSqlite.Query(db, "select max(Id) from Notification", s => newest = Native.SystemSqlite.Int64(s, 0));
            if (after < 0 || newest <= after) return;
            Native.SystemSqlite.Query(db, "select h.PrimaryId, n.Payload from Notification n join NotificationHandler h on h.RecordId = n.HandlerId " +
                                          $"where n.Id > {after} and n.Type = 'toast' and n.ArrivalTime >= {from} order by n.Id desc limit 4", s =>
            {
                if (Parse(Native.SystemSqlite.Text(s, 0) ?? "", Native.SystemSqlite.BlobText(s, 1)) is { } t) found.Add(t);
            });
        });
        found.Reverse();
        return (opened ? newest : -1, found);
    }

    [GeneratedRegex(@"<text\b([^>]*)>(.*?)</text>", RegexOptions.Singleline)]
    private static partial Regex TextTag();

    /// The toast's lines: the first is the title, the rest the line under it; the attribution line (a website's name) left out.
    private static Toast? Parse(string app, string xml)
    {
        var lines = new List<string>();
        foreach (Match m in TextTag().Matches(xml))
        {
            if (m.Groups[1].Value.Contains("attribution")) continue;
            string line = WebUtility.HtmlDecode(m.Groups[2].Value).Trim();
            if (line.Length > 0) lines.Add(line);
        }
        string name = NameOf(app);
        if (lines.Count == 0) return null;
        return new Toast(app, name, lines[0], lines.Count > 1 ? string.Join(" ", lines.GetRange(1, lines.Count - 1)) : null);
    }

    /// The app as the Start menu names it, else from its id.
    private static string NameOf(string app)
    {
        lock (names)
            if (names.TryGetValue(app, out var known)) return known;
        string name = Music.OtherApps.ShellName(app) ?? Music.OtherApps.CleanName(app);
        lock (names) names[app] = name;
        return name;
    }

    /// The card's click: Windows' notification center (PillTaskbar puts it under the tray).
    private static void OpenCenter()
    {
        try
        {
            Native.Win32.AllowSetForegroundWindow(-1);
            Process.Start(new ProcessStartInfo("ms-actioncenter:") { UseShellExecute = true });
        }
        catch (Exception e)
        {
            Log.Error("notification center", e);
        }
    }

    [LibraryImport("user32.dll", EntryPoint = "RegisterWindowMessageW", StringMarshalling = StringMarshalling.Utf16)] private static partial uint RegisterWindowMessage(string name);
    [LibraryImport("user32.dll", EntryPoint = "GetPropW", StringMarshalling = StringMarshalling.Utf16)] private static partial IntPtr GetProp(IntPtr hwnd, string name);
    [LibraryImport("user32.dll", EntryPoint = "SetPropW", StringMarshalling = StringMarshalling.Utf16)][return: MarshalAs(UnmanagedType.Bool)] private static partial bool SetProp(IntPtr hwnd, string name, IntPtr data);
    [LibraryImport("user32.dll", EntryPoint = "RemovePropW", StringMarshalling = StringMarshalling.Utf16)] private static partial IntPtr RemoveProp(IntPtr hwnd, string name);
    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool SystemParametersInfo(uint action, uint param, out uint value, uint winIni);
}
