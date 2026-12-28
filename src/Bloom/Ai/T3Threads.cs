using System;
using System.Collections.Concurrent;
using System.IO;
using System.Text.RegularExpressions;
using Bloom.Core;

namespace Bloom.Ai;

/// T3 Code, a desktop app that runs Claude Code and Codex for its threads: the thread a Claude Code session or Codex
/// thread runs in, read from T3's own state (userdata\statev2.sqlite, read only: each provider thread's payload names
/// its `nativeId`, the session's id), and the link that brings T3 forward at that thread
/// (t3code://threads/<environment>/<thread>, the scheme T3 registers).
internal static partial class T3Threads
{
    private const int MostRemembered = 512;

    /// T3's state, over one connection for everything read of it here.
    private static readonly Native.SqliteReader state = new(() => Path.Combine(UserData, "statev2.sqlite"));

    /// The threads sessions were last found in, and the thread that started each as a sub-session (null: none). A
    /// session keeps its thread, and looking for one goes through every thread T3 keeps.
    private static readonly ConcurrentDictionary<string, (string Thread, string? Parent)> threadOf = new(StringComparer.Ordinal);

    private static string UserData => T3Settings.UserData;

    [GeneratedRegex(@"^[0-9A-Za-z-]{8,64}$")]
    private static partial Regex SessionId();

    /// The link to the T3 thread `session` runs in; null when T3 Code isn't on this computer, or no thread it keeps (and
    /// hasn't deleted) has that session.
    public static string? Link(string session) => Thread(session) is { } thread && EnvironmentId() is { } environment ? LinkTo(environment, thread) : null;

    /// The id of the T3 thread `session` runs in (what T3's own tools take), looked for anew, as something is about to be
    /// done to that thread; null as for Link.
    public static string? Thread(string session)
    {
        if (!SessionId().IsMatch(session)) return null; // it goes into the query as it is
        try
        {
            string? thread = null;
            state.Read(h => thread = Place(h, session)?.Thread);
            return thread;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or DllNotFoundException or EntryPointNotFoundException)
        {
            Log.Error("t3 thread", e); // another T3 version's tables, or no SQLite: the caller raises the window instead
            return null;
        }
    }

    /// The same as last found, looked for only when it never was: for what an add-on asks as long as its cards show.
    public static string? KnownThread(string session) => threadOf.TryGetValue(session, out var known) ? known.Thread : Thread(session);

    /// `session`'s thread in T3's state now, and the thread that started it as a sub-session.
    private static (string Thread, string? Parent)? Place(IntPtr h, string session)
    {
        string? thread = null, payload = null;
        Native.SystemSqlite.Query(h,
            "select t.thread_id, t.payload_json from orchestration_v2_projection_provider_threads p " +
            "join orchestration_v2_projection_threads t on t.thread_id = p.thread_id " +
            $"where p.payload_json like '%\"nativeId\":\"{session}\"%' and t.deleted_at is null order by p.updated_at desc limit 1",
            row =>
            {
                thread = Native.SystemSqlite.Text(row, 0);
                payload = Native.SystemSqlite.Text(row, 1);
            });
        if (thread is not { Length: > 0 })
        {
            threadOf.TryRemove(session, out _); // its thread was deleted
            return null;
        }
        if (threadOf.Count >= MostRemembered) threadOf.Clear();
        return threadOf[session] = (thread, ParentThread(payload));
    }

    /// What T3's links call this computer's T3; null when T3 Code isn't on it.
    private static string? EnvironmentId()
    {
        string file = Path.Combine(UserData, "environment-id");
        try
        {
            return File.Exists(file) && File.ReadAllText(file).Trim() is { Length: > 0 } id ? id : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("t3 thread", e);
            return null;
        }
    }

    internal static string LinkTo(string environment, string thread) => $"t3code://threads/{Uri.EscapeDataString(environment)}/{Uri.EscapeDataString(thread)}";
}
