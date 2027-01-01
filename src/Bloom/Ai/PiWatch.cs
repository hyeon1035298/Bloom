using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Enumeration;
using System.Linq;

namespace Bloom.Ai;

/// The turns of pi and omp (oh-my-pi), read from the session files both write themselves, whichever way they were started
/// (terminal, RPC, T3 Code); nothing is started or asked. A session is one append-only JSONL file, in a folder per
/// project below the session folder or straight in it (PiFolder). Each look reads only what was added since the last one.
/// There is no process id in a file, so a turn whose process was killed stands until PiSession finds it quiet.
internal sealed class PiWatch(Func<IEnumerable<PiFolder>>? findFolders = null)
{
    // a file seen for the first time: its end, and when that isn't all of it, its start for the header and the name
    private const int FirstRead = 256 * 1024, HeadRead = 64 * 1024, LineRead = 16 * 1024;
    private const int TitleLine = 512; // omp keeps 256 bytes for the title at the start of its files
    private const string Pattern = "*.jsonl";
    // omp keeps its file open, and Windows may list an old time for it until omp lets go of it
    private static readonly TimeSpan Recent = TimeSpan.FromHours(8), RecentOpen = TimeSpan.FromDays(2);
    private static readonly TimeSpan ScanEvery = TimeSpan.FromSeconds(10), HomesEvery = TimeSpan.FromMinutes(2);

    /// How far one file was read.
    private sealed class Log(string path, string tool, DateTime newsAfter)
    {
        public readonly FileInfo Info = new(path);
        public readonly string Tool = tool;
        public PiSession Session = new(tool);
        public DateTime NewsAfter = newsAfter; // a completion the first read finds is news only when it is later
        public DateTime Written; // the last write (UTC) when it was read
        public long Offset = -1; // after the last whole line; -1: not read yet
        public long ReadTo = -1; // including an unfinished line: leave it alone until the file changes
        public readonly byte[] End = new byte[64]; // how the last whole line ends, to tell a file that was written anew
        public int EndLength;
        public long EndAt;
    }

    private PiFolder[] folders = [];
    private readonly Dictionary<string, Log> logs = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> skipped = new(StringComparer.OrdinalIgnoreCase); // no news in these: known by name while a scan lists them
    private DateTime lastScan, homesAt;

    public TimeSpan UntilHomes => HomesEvery - (DateTime.UtcNow - homesAt);

    /// A turn completed (not stopped or failed), seen as it happened: the task and how long it took.
    public event Action<AgentTask, TimeSpan>? Finished;

    /// Some file may be written without a change notification (HasWrites): omp's. pi closes its file after every line.
    public bool HasLogs => logs.Values.Any(l => l.Tool == PiFolder.Omp);

    /// omp keeps its file open, and Windows may hold the notification back until it is closed. Looks at the followed files
    /// only, without a folder listing or a read.
    public bool HasWrites()
    {
        foreach (var log in logs.Values)
        {
            if (log.Tool != PiFolder.Omp) continue;
            log.Info.Refresh();
            if (!log.Info.Exists || log.Info.Length != Math.Max(0, log.ReadTo) || log.Info.LastWriteTimeUtc != log.Written) return true;
        }
        return false;
    }

    /// The turns working or waiting now (subagents and Bloom's own runs left out).
    public List<AgentTask> Poll(SessionChanges? changes = null, bool discover = false)
    {
        if (changes is not null || discover || DateTime.UtcNow - lastScan > ScanEvery) Scan(changes);
        LogLines? reader = null;
        // two folders can hold a file of one session: only the one written last counts, open or not, as on a run card
        var newest = new Dictionary<(string Tool, string Id), Log>();
        var finished = new List<(PiSession Session, AgentTask Turn, TimeSpan Took)>();
        foreach (var (file, log) in logs)
        {
            if (!Follow(log, finished, ref reader)) logs.Remove(file);
            else if (log.Session.Skip)
            {
                logs.Remove(file);
                skipped.Add(file);
            }
            else if (log.Session.Id is { } id && (!newest.TryGetValue((log.Tool, id), out var other) || log.Written > other.Written))
                newest[(log.Tool, id)] = log;
        }
        foreach (var (session, turn, took) in finished)
            if (newest.Values.Any(l => l.Session == session)) Finished?.Invoke(turn, took);
        // omp goes on in a new file under a new id when something else writes to its own: the turn left there is the same one
        foreach (var ((tool, _), log) in newest)
            if (log.Session.ContinuationOf is { } from && newest.TryGetValue((tool, from), out var left) && left.Session.Since == log.Session.Since)
                left.Session.Close();
        var now = DateTime.UtcNow;
        return newest.Values.Where(l => l.Session.Working(now)).Select(l => l.Session.Task()).ToList();
    }

    private static TimeSpan Kept(string tool) => tool == PiFolder.Omp ? RecentOpen : Recent;

    /// New files; ones quiet for long are let go (Follow).
    private void Scan(SessionChanges? changes)
    {
        // A file listed for the first time may hold a whole turn from between two looks, never news from before the first.
        var now = DateTime.UtcNow;
        var newsAfter = lastScan == default ? now : lastScan;
        lastScan = now;
        if (UntilHomes <= TimeSpan.Zero)
        {
            folders = (findFolders?.Invoke() ?? PiFolder.All()).ToArray();
            homesAt = now;
        }
        if (changes is not null)
            foreach (var folder in folders) changes.WatchTree(folder.Folder, Pattern);
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 1, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true };
        var stillSkipped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (tool, folder) in folders)
        {
            if (!Directory.Exists(folder)) continue;
            var since = now - Kept(tool);
            try
            {
                foreach (string file in new FileSystemEnumerable<string>(folder, (ref FileSystemEntry e) => e.ToFullPath(), options)
                {
                    ShouldIncludePredicate = (ref FileSystemEntry e) => !e.IsDirectory && e.LastWriteTimeUtc.UtcDateTime > since
                        && e.FileName.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase),
                })
                    if (skipped.Contains(file)) stillSkipped.Add(file);
                    else if (!logs.ContainsKey(file)) logs[file] = new Log(file, tool, newsAfter);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                /* the next scan */
            }
        }
        skipped = stillSkipped;
    }

    /// What the file got since the last look (whole lines only). False once it is gone or was quiet for long; a turn left
    /// open is kept as long as omp's files are, and a completion after that is still found by the first read.
    private static bool Follow(Log log, List<(PiSession Session, AgentTask Turn, TimeSpan Took)> finished, ref LogLines? reader)
    {
        try
        {
            log.Info.Refresh();
            long length = log.Info.Length;
            var written = log.Info.LastWriteTimeUtc;
            if (DateTime.UtcNow - written > (log.Session.TurnOpen ? RecentOpen : Kept(log.Tool))) return false;
            if (length == log.ReadTo && written == log.Written) return true;
            if (log.Offset >= 0 && !GoesOn(log, length))
            {
                if (log.Session.LastEvent > log.NewsAfter) log.NewsAfter = log.Session.LastEvent;
                log.Session = new PiSession(log.Tool);
                log.Offset = -1;
                log.EndLength = 0;
            }
            Read(log, length, written, finished, reader ??= new LogLines(first: LineRead));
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

    private static void Read(Log log, long length, DateTime written, List<(PiSession Session, AgentTask Turn, TimeSpan Took)> finished, LogLines reader)
    {
        var session = log.Session;
        var now = DateTime.UtcNow;
        bool first = log.Offset < 0;
        long start = first ? Math.Max(0, length - FirstRead) : log.Offset;
        if (first && start > 0)
        {
            reader.ReadMemory(log.Info.FullName, 0, (line, _) =>
            {
                PiEntry.TryRead(line.Span, out var e);
                session.Step(e, now);
            }, HeadRead);
            session.Gap();
        }
        long before = reader.Bytes, offset = start;
        if (!session.Skip)
            offset = reader.ReadMemory(log.Info.FullName, start, (line, at) =>
            {
                if (session.Skip || first && start > 0 && at == start) return; // the second: cut at the start of the tail
                log.EndLength = Math.Min(line.Length, log.End.Length);
                line.Span[^log.EndLength..].CopyTo(log.End);
                log.EndAt = at + line.Length;
                if (!first) log.Offset = log.EndAt + 1; // should the rest fail to be read, this line isn't read twice
                PiEntry.TryRead(line.Span, out var e);
                if (session.Step(e, now) is { } took && (!first || e.At > log.NewsAfter)) finished.Add((session, session.Task(), took));
            }, length);
        log.ReadTo = start + (reader.Bytes - before);
        log.Written = written;
        if (session.Id is not null) log.Offset = offset;
        else if (offset > start) log.Session = new PiSession(log.Tool); // omp's title alone so far: read it again with the header
    }

    /// Whether what was read still stands where it was. omp writes its title over the first line in place: that is read
    /// again on the way.
    private static bool GoesOn(Log log, long length)
    {
        // A write without growth may replace the header or a name while leaving the last line intact.
        if (length <= log.ReadTo || length < log.Offset) return false;
        using var file = new FileStream(log.Info.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1);
        Span<byte> bytes = stackalloc byte[TitleLine];
        if (log.Session.TitleSlot)
        {
            int got = file.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
            int end = bytes[..got].IndexOf((byte)'\n');
            if (end > 0 && PiEntry.TryRead(bytes[..end], out var e) && e.Type == "title") log.Session.Step(e, DateTime.UtcNow);
        }
        file.Position = log.EndAt - log.EndLength;
        bytes = bytes[..log.EndLength];
        return file.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false) == bytes.Length && bytes.SequenceEqual(log.End.AsSpan(0, log.EndLength));
    }
}
