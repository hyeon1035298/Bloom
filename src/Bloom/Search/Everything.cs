using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Interop;
using System.Windows.Threading;
using Bloom.Core;
using Bloom.Native;
using Bloom.WinKey;

namespace Bloom.Search;

internal sealed class EvItem
{
    public string Name = "", Dir = "";
    public bool IsFolder;
    public long Size = -1;
    public DateTime? Modified;

    public string FullPath => Dir.Length == 0 ? Name : Path.Combine(Dir, Name);
}

/// Everything 1.4 over its WM_COPYDATA IPC (EVERYTHING_IPC_QUERY2W), no SDK DLL: the query goes to
/// the EVERYTHING_TASKBAR_NOTIFICATION window and the result list comes back to our message window.
/// Layouts follow Everything's everything_ipc.h (cross-checked with the IbEverythingLib binding).
/// Several Everythings can answer: the user's own (the default instance) is asked first, then Bloom's embedded one
/// (EmbeddedEverything, its window class carries the instance's name); a dev copy asks the installed Bloom's before its
/// own (EmbeddedEverything.OtherInstances).
internal sealed class EverythingClient : IDisposable
{
    private const uint QUERY2W = 18;
    private const uint REQ_NAME = 0x1, REQ_PATH = 0x2, REQ_SIZE = 0x10, REQ_DATE_MODIFIED = 0x40;
    private const uint ITEM_FOLDER = 0x1, ITEM_DRIVE = 0x2;
    public const uint SortName = 1, SortDateModifiedDesc = 14, SortRunCountDesc = 20;

    /// What came back: how many match in all, and the items asked for.
    private sealed record Reply(int Total, List<EvItem> Items);

    private readonly HwndSource window;
    private volatile bool disposed;
    private readonly Dictionary<uint, (TaskCompletionSource<Reply?> Done, DispatcherTimer GiveUp)> pending = new();
    private uint nextId = 0x41530000;
    private readonly string own;
    private readonly bool ownFirst;

    /// `own`: the embedded instance's name (null: this Bloom's, Paths.InstanceId); `ownFirst`: the test switch
    /// (EmbeddedEverything.Force) asks it first.
    public EverythingClient(string? own = null, bool ownFirst = false)
    {
        this.own = own ?? Paths.InstanceId;
        this.ownFirst = ownFirst;
        var p = new HwndSourceParameters("BloomEverything") { ParentWindow = Win32.HWND_MESSAGE, Width = 0, Height = 0, WindowStyle = 0 };
        window = new HwndSource(p);
        window.AddHook(Hook);
        Win32.ChangeWindowMessageFilterEx(window.Handle, Win32.WM_COPYDATA, 1, IntPtr.Zero); // replies from an elevated Everything
    }

    /// The first window of `order` that `find` finds (zero: none).
    internal static IntPtr Find(Func<string, IntPtr> find, IEnumerable<string> order)
    {
        foreach (string cls in order)
            if (find(cls) is var hwnd && hwnd != IntPtr.Zero) return hwnd;
        return IntPtr.Zero;
    }

    private IntPtr Find() => Find(static cls => Win32.FindWindow(cls, null), EmbeddedEverything.QueryOrder(own, ownFirst));

    private IntPtr FindOwn() => Win32.FindWindow(EmbeddedEverything.NotifyClass(own), null);

    public bool Running => !Demo.On && Find() != IntPtr.Zero; // recording mode: as if Everything were off

    /// An Everything that answers before this copy's own runs (EmbeddedEverything.OtherInstances): the user's own, or for
    /// a dev copy the installed Bloom's (the embedded one stays off beside it, and queries go to it).
    public bool UserRunning => !Demo.On && FindUser(own).Hwnd != IntPtr.Zero;

    /// The first of EmbeddedEverything.OtherInstances(own) that runs, and its instance (null: the default one).
    private static (IntPtr Hwnd, string? Instance) FindUser(string own)
    {
        foreach (string? instance in EmbeddedEverything.OtherInstances(own))
            if (Win32.FindWindow(EmbeddedEverything.NotifyClass(instance), null) is var hwnd && hwnd != IntPtr.Zero) return (hwnd, instance);
        return (IntPtr.Zero, null);
    }

    /// The Everything that answers instead of this copy's own (FindUser) and its program, from one look; null when none
    /// runs, or in the recording mode.
    public static (string Exe, string? Instance)? Answering()
    {
        if (Demo.On) return null;
        var (hwnd, instance) = FindUser(Paths.InstanceId);
        return RunningExe(hwnd) is { } exe ? (exe, instance) : null;
    }

    /// The program of the Everything whose window `hwnd` is (null: none, or not an Everything).
    private static string? RunningExe(IntPtr hwnd) =>
        hwnd != IntPtr.Zero && Win32.GetWindowThreadProcessId(hwnd, out uint pid) != 0 && Win32.ProcessPath(pid) is { } exe && EmbeddedEverything.IsEverythingExe(exe) ? exe : null;

    /// The one a query goes to now is the embedded one.
    public bool OwnAnswers => !Demo.On && Find() is var hwnd && hwnd != IntPtr.Zero && hwnd == FindOwn();

    /// The user's Everything program: the one running (the default instance, else 1.5 alpha's), else where its setup put
    /// it (the registry, then Program Files, 1.5 alpha's folder last). Null when the user has none. Never the installed
    /// Bloom's run copy (a dev copy's other answering instance): started without its instance it would index as a second
    /// default one.
    public static string? ExePath()
    {
        if (RunningExe(FindUser(Paths.InstalledInstanceId).Hwnd) is { } exe) return exe;
        try
        {
            using var key = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64).OpenSubKey(@"SOFTWARE\voidtools\Everything");
            if (key?.GetValue("InstallLocation") is string dir && dir.Length > 0 && Path.Combine(dir, "Everything.exe") is var installed && File.Exists(installed)) return installed;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            // unreadable: Program Files below
        }
        foreach (var folder in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
            if (Path.Combine(Environment.GetFolderPath(folder), "Everything", "Everything.exe") is var p && File.Exists(p)) return p;
        string alpha = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Everything " + EmbeddedEverything.AlphaInstance, EmbeddedEverything.AlphaExeName);
        return File.Exists(alpha) ? alpha : null;
    }

    /// null when Everything is not running or did not answer. Any thread: the bookkeeping stays on the thread of the
    /// reply window (the UI thread), and only the send leaves it. SendMessageTimeout returns once Everything has
    /// searched, so on the UI thread every typed pause in a file search stopped Bloom for as long as Everything took
    /// (up to the 1.5 s time-out on a busy PC); Everything's reply reaches the window meanwhile, as before.
    public async Task<List<EvItem>?> Query(string search, int max, uint sort) => (await Ask(search, max, sort, own: false))?.Items;

    /// The first `want` items of a search that nearly everything matches, those in noise folders left out here: to do that
    /// Everything itself would make the path of all of them. Only where too few are left is it asked to (NoiseFolders).
    public async Task<List<EvItem>?> OutsideNoise(string search, int want, uint sort)
    {
        if (await Ask(search, want * Beyond, sort, own: false) is not { } all) return null;
        var kept = all.Items.FindAll(f => !NoiseFolders.Hold(f.Dir));
        if (kept.Count >= want) return kept.GetRange(0, want);
        return all.Total <= all.Items.Count ? kept : await Query(search + NoiseFolders.Without, want, sort) ?? kept;
    }

    /// How many times as many as wanted are looked through first.
    private const int Beyond = 7;

    /// How many items match `search` (null: no answer), asked of the one a query goes to, or of the embedded one (`own`).
    public async Task<int?> Count(string search, bool own = false) => (await Ask(search, 0, SortName, own))?.Total;

    private Task<Reply?> Ask(string search, int max, uint sort, bool own)
    {
        if (disposed) return Task.FromResult<Reply?>(null);
        var ui = window.Dispatcher;
        if (ui.HasShutdownStarted) return Task.FromResult<Reply?>(null);
        if (!ui.CheckAccess()) return ui.InvokeAsync(() => Ask(search, max, sort, own)).Task.Unwrap();
        IntPtr ev = Demo.On ? IntPtr.Zero : own ? FindOwn() : Find();
        if (ev == IntPtr.Zero) return Task.FromResult<Reply?>(null);
        uint id = ++nextId;
        var tcs = new TaskCompletionSource<Reply?>(TaskCreationOptions.RunContinuationsAsynchronously);
        // a reply normally arrives within milliseconds; never leave a caller hanging (stopped when it comes)
        var timer = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromSeconds(3) };
        timer.Tick += (_, _) => Drop(id);
        pending[id] = (tcs, timer);
        IntPtr reply = window.Handle;
        byte[] text = Encoding.Unicode.GetBytes(search + "\0");
        _ = Task.Run(() =>
        {
            if (!disposed && !Send(ev, reply, id, text, max, sort)) ui.BeginInvoke(() => Drop(id));
        });
        timer.Start();
        return tcs.Task;
    }

    /// A query that will get no answer: its caller gets null (the UI thread).
    private void Drop(uint id)
    {
        if (!pending.Remove(id, out var p)) return;
        p.GiveUp.Stop();
        p.Done.TrySetResult(null);
    }

    /// EVERYTHING_IPC_QUERY2W to Everything's window; false when it could not be delivered or was refused.
    private static bool Send(IntPtr ev, IntPtr reply, uint id, byte[] text, int max, uint sort)
    {
        int size = 28 + text.Length;
        IntPtr buf = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.WriteInt32(buf, 0, (int)reply.ToInt64()); // reply_hwnd (32 bits are enough)
            Marshal.WriteInt32(buf, 4, (int)id); // reply_copydata_message
            Marshal.WriteInt32(buf, 8, 0); // search flags
            Marshal.WriteInt32(buf, 12, 0); // offset
            Marshal.WriteInt32(buf, 16, max);
            Marshal.WriteInt32(buf, 20, (int)(REQ_NAME | REQ_PATH | REQ_SIZE | REQ_DATE_MODIFIED));
            Marshal.WriteInt32(buf, 24, (int)sort);
            Marshal.Copy(text, 0, buf + 28, text.Length);
            var cds = new Win32.COPYDATASTRUCT { dwData = (UIntPtr)QUERY2W, cbData = size, lpData = buf };
            IntPtr ok = Win32.SendMessageTimeout(ev, Win32.WM_COPYDATA, reply, ref cds, 0x2 /* SMTO_ABORTIFHUNG */, 1500, out IntPtr res);
            return ok != IntPtr.Zero && res != IntPtr.Zero;
        }
        finally
        {
            Marshal.FreeHGlobal(buf);
        }
    }

    private unsafe IntPtr Hook(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg != (int)Win32.WM_COPYDATA) return IntPtr.Zero;
        var cds = *(Win32.COPYDATASTRUCT*)l;
        uint id = (uint)cds.dwData.ToUInt64();
        if (!pending.Remove(id, out var p)) return IntPtr.Zero;
        p.GiveUp.Stop();
        try
        {
            // read where Everything's reply is (valid while this message is handled), not copied out first
            var reply = new ReadOnlySpan<byte>((void*)cds.lpData, cds.cbData);
            p.Done.TrySetResult(new Reply(Total(reply), Parse(reply)));
        }
        catch (Exception e)
        {
            Log.Error("everything parse", e);
            p.Done.TrySetResult(null);
        }
        handled = true;
        return new IntPtr(1);
    }

    /// EVERYTHING_IPC_LIST2's totitems: how many match, however many came back.
    internal static int Total(ReadOnlySpan<byte> d) => d.Length < 4 ? 0 : BinaryPrimitives.ReadInt32LittleEndian(d);

    internal static List<EvItem> Parse(ReadOnlySpan<byte> d)
    {
        var list = new List<EvItem>();
        if (d.Length < 20) return list;
        int num = BinaryPrimitives.ReadInt32LittleEndian(d[4..]);
        uint flags = BinaryPrimitives.ReadUInt32LittleEndian(d[12..]);
        for (int i = 0; i < num; i++)
        {
            int at = 20 + i * 8;
            if (at + 8 > d.Length) break;
            uint itemFlags = BinaryPrimitives.ReadUInt32LittleEndian(d[at..]);
            int p = BinaryPrimitives.ReadInt32LittleEndian(d[(at + 4)..]);
            var item = new EvItem { IsFolder = (itemFlags & (ITEM_FOLDER | ITEM_DRIVE)) != 0 };
            if ((flags & REQ_NAME) != 0) item.Name = ReadStr(d, ref p);
            if ((flags & REQ_PATH) != 0) item.Dir = ReadStr(d, ref p);
            if ((flags & 0x4) != 0) ReadStr(d, ref p); // full path (not requested)
            if ((flags & 0x8) != 0) ReadStr(d, ref p); // extension (not requested)
            if ((flags & REQ_SIZE) != 0)
            {
                item.Size = BinaryPrimitives.ReadInt64LittleEndian(d[p..]);
                p += 8;
            }
            if ((flags & 0x20) != 0) p += 8; // date created (not requested)
            if ((flags & REQ_DATE_MODIFIED) != 0)
            {
                long ft = BinaryPrimitives.ReadInt64LittleEndian(d[p..]);
                p += 8;
                if (ft > 0 && ft < DateTime.MaxValue.ToFileTimeUtc()) item.Modified = DateTime.FromFileTime(ft);
            }
            list.Add(item);
        }
        return list;
    }

    private static string ReadStr(ReadOnlySpan<byte> d, ref int p)
    {
        int len = BinaryPrimitives.ReadInt32LittleEndian(d[p..]);
        p += 4;
        string s = Encoding.Unicode.GetString(d.Slice(p, len * 2));
        p += (len + 1) * 2;
        return s;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        foreach (var p in pending.Values)
        {
            p.GiveUp.Stop();
            p.Done.TrySetResult(null);
        }
        pending.Clear();
        window.Dispose();
    }
}
