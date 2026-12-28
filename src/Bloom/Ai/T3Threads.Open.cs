using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.Ai;

/// T3에서 열기. T3 treats the link of an archived thread as one to a thread that isn't there and goes to its first page,
/// and 빠른 AI archives its threads once they are answered: such a thread leaves T3's archive before the link goes, and
/// stays out of it (Opened), so it doesn't vanish from under whoever reads it there.
internal static partial class T3Threads
{
    /// T3 started by the link itself: how long to wait for it, and between two looks.
    private static readonly TimeSpan StartWait = TimeSpan.FromSeconds(40), StartLook = TimeSpan.FromSeconds(1);

    /// T3's window hears of a thread back in its list a moment after its server took it out of the archive.
    private static readonly TimeSpan ListLag = TimeSpan.FromMilliseconds(400);

    private static readonly ConcurrentDictionary<string, bool> opened = new(StringComparer.Ordinal);

    /// How a link goes to T3 (Go); a test's stand-in may take its place.
    internal static Func<string, bool> Send = Go;

    /// `thread` was opened in T3 from here since Bloom started.
    public static bool Opened(string thread) => opened.ContainsKey(thread);

    /// T3 brought forward at the thread `session` runs in; false when there is none (the caller raises the session's
    /// window instead).
    public static bool Open(string session) => Thread(session) is { } thread && OpenThread(thread);

    /// T3 brought forward at its thread `thread` (an id T3's tools gave); false when T3 Code isn't on this computer.
    public static bool OpenThread(string thread)
    {
        if (EnvironmentId() is not { } environment) return false;
        opened[thread] = true;
        string link = LinkTo(environment, thread);
        if (!Archived(thread)) return Send(link);
        _ = OpenArchived(thread, link);
        return true;
    }

    /// The link goes whatever the archive says: T3 in front is still what was asked for. With T3 closed, the link starts
    /// it, and goes again once T3 took the thread out.
    private static async Task OpenArchived(string thread, string link)
    {
        bool running = T3Agent.OriginOf() is not null;
        if (running) await Unarchive(thread);
        if (!Send(link) || running || !T3Agent.Present) return;
        for (var until = DateTime.UtcNow + StartWait; DateTime.UtcNow < until;)
        {
            await Task.Delay(StartLook);
            if (T3Agent.OriginOf() is null || !await Unarchive(thread)) continue;
            Send(link);
            return;
        }
    }

    private static async Task<bool> Unarchive(string thread)
    {
        var got = await T3Agent.Act("t3_thread_organize", T3Chats.OrganizeArgs(thread, "unarchive"), CancellationToken.None);
        if (got.Ok) await Task.Delay(ListLag);
        else Log.Write("t3 open: unarchive " + got.Why);
        return got.Ok;
    }

    /// `thread` is in T3's archive; false too when T3's state can't tell.
    internal static bool Archived(string thread)
    {
        try
        {
            bool archived = false;
            state.Read(h => Native.SystemSqlite.Query(h,
                $"select archived_at from orchestration_v2_projection_threads where thread_id = {Literal(thread)}",
                row => archived = Native.SystemSqlite.Text(row, 0) is { Length: > 0 }));
            return archived;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or DllNotFoundException or EntryPointNotFoundException)
        {
            Log.Error("t3 open", e);
            return false;
        }
    }

    private static bool Go(string link)
    {
        try
        {
            Native.Win32.AllowSetForegroundWindow(-1); // T3's running copy gets the link and comes forward
            Process.Start(new ProcessStartInfo(link) { UseShellExecute = true })?.Dispose();
            return true;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Error("t3 thread", e); // the scheme isn't registered
            return false;
        }
    }
}
