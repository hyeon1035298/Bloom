using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Bloom.Core;

namespace Bloom.Ai;

/// Codex's turns, read from the session logs Codex writes itself (the desktop app, CLI and IDE all do; nothing is
/// started): CODEX_HOME\sessions\YYYY\MM\DD\rollout-*-<thread id>.jsonl, where a turn runs from event_msg task_started to
/// task_complete | turn_aborted with approval requests in between; thread names in session_index.jsonl. Each look reads
/// only what was added since the last one. Every Codex folder is followed (Homes): T3 Code runs its Codex threads with
/// folders of their own (~/.codex-local-*).
internal sealed partial class CodexWatch(Func<IEnumerable<string>>? findHomes = null)
{
    private const int FirstRead = 256 * 1024; // a log seen for the first time: only its end, without news
    private static readonly TimeSpan Stale = TimeSpan.FromMinutes(40), Recent = TimeSpan.FromHours(8), PidRecheck = TimeSpan.FromSeconds(15);
    // the day folders are listed for new logs every 10 s; the Codex folders themselves (a listing of the user's folder)
    // every two minutes
    private static readonly TimeSpan ScanEvery = TimeSpan.FromSeconds(10), HomesEvery = TimeSpan.FromMinutes(2);

    /// One log's state.
    internal sealed class Thread
    {
        public string Id = "";
        public FileInfo? Log; // retained from the day listing for metadata-only checks between turns
        public DateTime Written; // the log's last write (UTC)
        public string? Cwd, Prompt;
        public string? Wants; // what the last request asked a yes for (counts while Waiting)
        public string? WaitCall; // the question's call: its output is the answer
        public bool Subagent, Headless, TurnOpen, Waiting;
        public DateTime TurnStart, LastEvent;
        public int? Pid; // the Codex process behind it, when CodexProcess could tell
        public DateTime PidAsked; // when (UTC)
        public long Offset = -1; // -1: not read yet
        public long ReadTo = -1; // including an unfinished line: leave it alone until the file changes
        public bool Skip; // Bloom's own run or a subagent: never news, so its lines are never read
    }

    private string[] homes = [];
    private readonly Dictionary<string, Thread> threads = new(StringComparer.OrdinalIgnoreCase);
    // the logs found to be Bloom's own runs or subagents (Skip): not followed, their names kept, while a scan still lists
    // them, so it passes them over
    private HashSet<string> skipped = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> names = new();
    private readonly Dictionary<string, long> indexOffsets = new(StringComparer.OrdinalIgnoreCase); // a folder → how far its session_index.jsonl is read
    private DateTime lastScan, homesAt;
    private List<(int id, DateTime started)>? running;
    public TimeSpan UntilHomes => HomesEvery - (DateTime.UtcNow - homesAt);
    public bool HasLogs => threads.Count > 0;

    /// A rollout can stay open across turns. Windows may defer its change notification until close,
    /// even after a flush. Check only tracked files then, without a directory scan or a log read.
    public bool HasWrites()
    {
        foreach (var t in threads.Values)
        {
            var info = t.Log!;
            info.Refresh();
            if (!info.Exists || info.Length != Math.Max(0, t.ReadTo) || info.LastWriteTimeUtc != t.Written) return true;
        }
        return false;
    }

    [GeneratedRegex(@"([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})\.jsonl$", RegexOptions.IgnoreCase)]
    private static partial Regex ThreadId();

    [GeneratedRegex(@"""cwd"":""((?:[^""\\]|\\.)*)""")]
    private static partial Regex MetaCwd();

    [GeneratedRegex(@"""(?:thread_)?source""\s*:\s*(?:""[^""]*|\{[^}]*)sub_?agent", RegexOptions.IgnoreCase)]
    private static partial Regex MetaSubagent();

    [GeneratedRegex(@"""(?:originator|(?:thread_)?source)""\s*:\s*""(?:codex[-_ ]?)?exec""", RegexOptions.IgnoreCase)]
    private static partial Regex MetaExec();

    /// A turn completed (not stopped), seen as it happened: the task and how long it took.
    public event Action<AgentTask, TimeSpan>? Finished;

    /// Every Codex folder the Run Card add-on follows too: CODEX_HOME, ~/.codex, the user's other ~/.codex-* folders and
    /// those of the ChatGPT accounts added in Bloom.
    public static IEnumerable<string> Homes()
    {
        string main = CodexAuth.DefaultHome();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.TrimEndingDirectorySeparator(main) };
        yield return main;
        string standard = Path.Combine(Core.Paths.Home, ".codex");
        if (seen.Add(standard)) yield return standard;
        foreach (var (root, pattern) in new[] { (Core.Paths.Home, ".codex-*"), (Path.Combine(Core.Paths.Local, "accounts"), "chatgpt-*") })
        {
            string[] found;
            try
            {
                found = Directory.GetDirectories(root, pattern);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                continue;
            }
            foreach (string d in found)
                if (seen.Add(Path.TrimEndingDirectorySeparator(d))) yield return d;
        }
    }

    /// The turns working or waiting now (subagents and Bloom's own runs left out).
    public List<AgentTask> Poll(SessionChanges? changes = null, bool discover = false)
    {
        running = null;
        if (changes is not null || discover || DateTime.UtcNow - lastScan > ScanEvery) Scan(changes);
        LogLines? reader = null;
        foreach (string home in homes) ReadNames(home, ref reader);
        var now = DateTime.Now;
        // two folders can hold a log of one conversation: only the one written last counts, open or not, as on a run card
        var newest = new Dictionary<string, (string File, Thread State)>(StringComparer.OrdinalIgnoreCase);
        var finished = new List<(Thread State, AgentTask Turn, TimeSpan Took)>();
        foreach (var (file, t) in threads)
        {
            if (!Follow(file, t, finished, ref reader)) threads.Remove(file);
            else if (t.Skip)
            {
                // never news: only its name stays, so it is not looked at again
                threads.Remove(file);
                skipped.Add(file);
            }
            else if (!newest.TryGetValue(t.Id, out var other) || t.Written > other.State.Written) newest[t.Id] = (file, t);
        }
        foreach (var (state, turn, took) in finished)
            if (newest.TryGetValue(state.Id, out var last) && last.State == state) Finished?.Invoke(turn, took);
        var list = new List<AgentTask>();
        foreach (var (file, t) in newest.Values)
            if (t.TurnOpen && !t.Subagent && !AgentText.IsBloomRun(t.Cwd) && now - t.LastEvent < Stale) list.Add(Task(file, t));
        return list;
    }

    /// New logs from today and yesterday; logs quiet for hours are let go.
    private void Scan(SessionChanges? changes)
    {
        lastScan = DateTime.UtcNow;
        if (UntilHomes <= TimeSpan.Zero)
        {
            homes = (findHomes?.Invoke() ?? Homes()).ToArray();
            homesAt = lastScan;
        }
        var today = DateTime.Today;
        if (changes is not null)
            foreach (string home in homes) changes.Watch(home, codex: true);
        var stillSkipped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (home, day) in homes.SelectMany(h => new[] { (h, today), (h, today.AddDays(-1)) }))
        {
            string dir = Path.Combine(home, "sessions", day.Year.ToString(CultureInfo.InvariantCulture), day.Month.ToString("00", CultureInfo.InvariantCulture), day.Day.ToString("00", CultureInfo.InvariantCulture));
            if (!Directory.Exists(dir)) continue;
            try
            {
                foreach (var f in new DirectoryInfo(dir).EnumerateFiles("rollout-*.jsonl"))
                    if (skipped.Contains(f.FullName)) stillSkipped.Add(f.FullName);
                    else if (!threads.ContainsKey(f.FullName) && DateTime.UtcNow - f.LastWriteTimeUtc < Recent)
                        threads[f.FullName] = new Thread { Id = ThreadId().Match(f.Name) is { Success: true } m ? m.Groups[1].Value : f.FullName, Log = f };
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                /* the next scan */
            }
        }
        skipped = stillSkipped; // a day's folder no longer listed takes its names with it
    }

    /// What the log got since the last look (whole lines only). False once the file is gone.
    private bool Follow(string file, Thread t, List<(Thread State, AgentTask Turn, TimeSpan Took)> finished, ref LogLines? reader)
    {
        try
        {
            var info = t.Log!;
            info.Refresh();
            long length = info.Length;
            bool unchanged = length == t.ReadTo && t.Written == info.LastWriteTimeUtc;
            t.Written = info.LastWriteTimeUtc;
            // Use the same metadata for age and length. An open turn can wait overnight; rediscovering
            // its log would silently swallow the completion.
            if (!t.TurnOpen && lastScan - t.Written > Recent) return false;
            if (length == t.Offset || unchanged)
            {
                t.ReadTo = length;
                return true;
            }
            bool first = t.Offset < 0;
            if (first)
            {
                if (length == 0) return true; // created before session_meta was written
                Meta(file, t);
                t.Skip = t.Subagent || AgentText.IsBloomRun(t.Cwd);
            }
            if (t.Skip)
            {
                t.Offset = length; // most of a day's logs are Bloom's own chats: left unread (was ~45 MB of garbage at start)
                return true;
            }
            long start = first ? Math.Max(0, length - FirstRead) : length < t.Offset ? 0 : t.Offset;
            reader ??= new LogLines(first: MetaRead);
            long before = reader.Bytes;
            long offset = reader.ReadMemory(file, start, (line, at) =>
            {
                if (first && start > 0 && at == start) return; // cut at the start of the tail
                var (ev, took) = Step(t, line);
                if (!first && ev == "done" && !t.Subagent && !AgentText.IsBloomRun(t.Cwd)) finished.Add((t, Task(file, t), took));
            }, length);
            t.ReadTo = start + (reader.Bytes - before);
            if (!first || offset > start) t.Offset = offset; // wait for a complete session_meta before trusting its flags
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            /* busy: the next look */
        }
        return true;
    }

    /// The first line (session_meta) says the folder and whether it is a subagent; it carries the whole instructions,
    /// so only its start is read and searched as text: 16 KB, or up to FirstRead when the folder isn't in those.
    private static void Meta(string file, Thread t)
    {
        string head = Head(file, MetaRead, out bool whole);
        if (!whole && !MetaCwd().IsMatch(head)) head = Head(file, FirstRead, out _);
        if (MetaCwd().Match(head) is { Success: true } m)
            try
            {
                t.Cwd = JsonSerializer.Deserialize<string>("\"" + m.Groups[1].Value + "\"");
            }
            catch (JsonException)
            {
                t.Cwd = null;
            }
        t.Subagent = MetaSubagent().IsMatch(head);
        t.Headless = MetaExec().IsMatch(head); // codex exec, run by a program
    }

    private const int MetaRead = 16 * 1024;

    /// The start of a log up to its first line's end (at most `bytes`; `whole`: the line ended within them).
    private static string Head(string file, int bytes, out bool whole)
    {
        using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var read = PooledBytes.Read(fs, (int)Math.Min(fs.Length, bytes));
        var got = read.Got;
        int nl = got.IndexOf((byte)'\n');
        whole = nl >= 0 || got.Length == fs.Length;
        return Encoding.UTF8.GetString(nl >= 0 ? got[..nl] : got);
    }

    /// The person's words, from whichever item carries them. What a program puts before them (tags, the folder's
    /// instructions) is no prompt.
    private static void Prompt(Thread t, string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        string line = text.TrimStart();
        if (line.StartsWith('<') || line.StartsWith("# AGENTS.md", StringComparison.Ordinal) || line.StartsWith("[T3 Code:", StringComparison.Ordinal)) return;
        t.Prompt = AgentText.Line(line);
        Resume(t);
    }

    private static void Content(Thread t, JsonElement message)
    {
        if (!message.TryGetProperty("content", out var parts)) return;
        if (parts.ValueKind == JsonValueKind.String) Prompt(t, parts.GetString());
        else if (parts.ValueKind == JsonValueKind.Array)
            foreach (var part in parts.EnumerateArray())
                if (Str(part, "type") is "input_text" or "text" or "Text") Prompt(t, Str(part, "text"));
    }

    /// The turn goes on: it was answered, or works again.
    private static void Resume(Thread t)
    {
        t.Waiting = false;
        t.WaitCall = t.Wants = null;
    }

    /// `call`: the call whose output answers it; null when only the person's words or further work end the wait.
    private static void Question(Thread t, JsonElement p, string? call)
    {
        t.Waiting = true;
        t.WaitCall = call;
        t.Wants = WaitWords.OfCodex("request_user_input", p);
    }

    private static DateTime StartedAt(JsonElement payload, DateTime fallback) =>
        payload.TryGetProperty("started_at", out var sa) && sa.ValueKind == JsonValueKind.Number && sa.TryGetInt64(out long s)
        && s > 0 && s <= DateTimeOffset.MaxValue.ToUnixTimeSeconds() ? DateTimeOffset.FromUnixTimeSeconds(s).LocalDateTime : fallback;

    /// One log line into the thread's state →"start" | "done" | "aborted" | null, and for "done" how long the turn took.
    internal static (string? ev, TimeSpan took) Step(Thread t, string line) => Step(t, Encoding.UTF8.GetBytes(line));

    private static (string? ev, TimeSpan took) Step(Thread t, ReadOnlyMemory<byte> line)
    {
        if (line.Length < 20 || line.Span.IndexOf("\"event_msg\""u8) < 0 && line.Span.IndexOf("\"response_item\""u8) < 0 && line.Span.IndexOf("\"turn_context\""u8) < 0)
            return (null, default);
        try
        {
            using var doc = JsonDocument.Parse(line);
            var r = doc.RootElement;
            var at = Str(r, "timestamp") is { } ts && DateTimeOffset.TryParse(ts, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? d.LocalDateTime : DateTime.Now;
            if (at > t.LastEvent) t.LastEvent = at;
            if (!r.TryGetProperty("payload", out var p) || p.ValueKind != JsonValueKind.Object) return (null, default);
            switch (Str(r, "type"))
            {
                case "turn_context":
                    if (Str(p, "cwd") is { Length: > 0 } cwd) t.Cwd = cwd;
                    return (null, default);
                case "response_item":
                    string kind = Str(p, "type") ?? "";
                    if (kind == "message" && Str(p, "role") == "user") Content(t, p);
                    else if (kind.EndsWith("call", StringComparison.Ordinal))
                    {
                        if (Str(p, "name") is "request_user_input" or "request_user_input_async") Question(t, p, Str(p, "call_id"));
                        else Resume(t); // it went on
                    }
                    else if (kind.EndsWith("call_output", StringComparison.Ordinal) && t.WaitCall is not null && Str(p, "call_id") == t.WaitCall) Resume(t);
                    return (null, default);
            }
            switch (Str(p, "type"))
            {
                case "task_started" or "turn_started":
                    t.TurnOpen = true;
                    Resume(t);
                    t.Prompt = null; // the last turn's
                    t.TurnStart = StartedAt(p, at);
                    return ("start", default);
                case "task_complete" or "turn_complete":
                    if (!t.TurnOpen) t.TurnStart = StartedAt(p, default); // its start was before the part of the log read
                    var took = p.TryGetProperty("duration_ms", out var dm) && dm.ValueKind == JsonValueKind.Number && dm.TryGetInt64(out long ms)
                        && ms > 0 && ms <= TimeSpan.MaxValue.Ticks / TimeSpan.TicksPerMillisecond ? TimeSpan.FromMilliseconds(ms)
                        : t.TurnStart != default && at > t.TurnStart ? at - t.TurnStart : TimeSpan.Zero;
                    t.TurnOpen = t.Waiting = false;
                    return ("done", took);
                case "turn_aborted" or "turn_failed":
                    t.TurnOpen = t.Waiting = false;
                    return ("aborted", default);
                case "user_message":
                    Prompt(t, Str(p, "message"));
                    return (null, default);
                case "exec_approval_request" or "apply_patch_approval_request" or "request_user_input" or "elicitation_request":
                    t.Waiting = true;
                    t.WaitCall = null;
                    t.Wants = WaitWords.OfCodex(Str(p, "type")!, p);
                    return (null, default);
                case "item_completed":
                    if (!p.TryGetProperty("item", out var item)) break;
                    string? done = Str(item, "type");
                    if (done == "UserMessage") Content(t, item);
                    // a question asked beside the work: its call returns at once, unanswered
                    else if (done == "AgentMessage" && item.TryGetProperty("questions", out var questions) && questions.ValueKind == JsonValueKind.Array && questions.GetArrayLength() > 0)
                        Question(t, item, Str(item, "delivery") == "async" ? null : Str(item, "id"));
                    else if (done is "CommandExecution" or "FileChange" or "McpToolCall") Resume(t);
                    return (null, default);
                case "exec_command_begin" or "exec_command_end":
                    Resume(t);
                    return (null, default);
            }
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            /* malformed JSON or a string that isn't valid UTF-8: keep following the log */
        }
        return (null, default);
    }

    private AgentTask Task(string file, Thread t)
    {
        string title = (names.TryGetValue(t.Id, out var name) ? AgentText.Title(name) : null) ?? t.Prompt ?? "Codex";
        return new AgentTask("codex:" + t.Id, "Codex", title, t.Prompt == title ? null : t.Prompt, t.Waiting, t.TurnStart == default ? t.LastEvent : t.TurnStart, t.Headless, t.Headless ? null : Pid(file, t), t.Waiting ? t.Wants : null);
    }

    /// The process behind a thread, asked again now and then (a thread can be resumed in another process).
    private int? Pid(string file, Thread t)
    {
        if (DateTime.UtcNow - t.PidAsked > PidRecheck)
        {
            t.PidAsked = DateTime.UtcNow;
            t.Pid = CodexProcess.Pick(running ??= CodexProcess.Running(), File.GetCreationTimeUtc(file));
        }
        return t.Pid;
    }

    /// Thread names (session_index.jsonl: id, thread_name), following the file like a log.
    private void ReadNames(string home, ref LogLines? reader)
    {
        string index = Path.Combine(home, "session_index.jsonl");
        try
        {
            var info = new FileInfo(index);
            if (!info.Exists) return;
            long length = info.Length;
            long indexOffset = indexOffsets.GetValueOrDefault(home, -1);
            if (length == indexOffset) return;
            if (indexOffset < 0 || length < indexOffset) indexOffset = Math.Max(0, length - (1024 * 1024));
            reader ??= new LogLines(first: MetaRead);
            indexOffsets[home] = reader.ReadMemory(index, indexOffset, (line, _) =>
            {
                if (!line.Span.StartsWith("{"u8)) return;
                try
                {
                    using var doc = JsonDocument.Parse(line);
                    if (Str(doc.RootElement, "id") is { } id && Str(doc.RootElement, "thread_name") is { } name) names[id] = name;
                }
                catch (Exception e) when (e is JsonException or InvalidOperationException)
                {
                    /* a cut line or invalid UTF-8 */
                }
            }, length);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            /* the next look */
        }
    }

    private static string? Str(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
