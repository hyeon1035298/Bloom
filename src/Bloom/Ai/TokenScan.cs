using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Enumeration;
using System.Linq;
using System.Runtime.InteropServices;
using Bloom.Core;

namespace Bloom.Ai;

/// One pass over the logs into a TokenIndex, on the thread that calls Run. The roots are each account's Claude Code
/// projects folder and Codex sessions and archived_sessions folders, and Antigravity's conversations folders (Roots),
/// met once each by their real path; a folder below them that is a link is not gone into. A file whose size and time are
/// as last seen is not opened; one that grew is read from its offset; one that shrank is read again from the start (its
/// keys keep it from counting twice). A Codex rollout is followed by its thread's uuid: moved to archived_sessions with
/// its time unchanged, or compressed to .zst (never read: no zstd reader), only its path changes. An Antigravity
/// conversation (a database, AntigravityLog) is followed by its uuid too, its size and time those of the .db and its
/// -wal together (new rows sit in the -wal until SQLite moves them over); one that changed is read whole again, the keys
/// of the calls counted before adding nothing. The files are read newest first, so the last days fill first
/// in a long first count. Between two files, at most every AskEvery, Wanted is asked (no: the pass stops there) and,
/// during the first count, Progress is told; Checkpoint saves every SaveEvery or SaveBytes of it, and so of a later pass
/// that meets SaveBytes or more of files new to it. The first count is
/// over once every file was tried: one that can't be read now (tried again next pass) or a line too long to keep
/// (LogLines) does not hold it open.
internal sealed class TokenScan
{
    public static readonly TimeSpan AskEvery = TimeSpan.FromSeconds(2), SaveEvery = TimeSpan.FromSeconds(20);
    public const long SaveBytes = 500L << 20;

    private readonly TokenIndex index;
    private readonly IReadOnlyList<(TokenSource Source, string Folder)> roots;

    public TokenScan(TokenIndex index, IReadOnlyList<(TokenSource Source, string Folder)> roots)
    {
        this.index = index;
        this.roots = roots;
    }

    /// Asked between files: false stops the pass there (no block wants the numbers, or a Reset came).
    public Func<bool> Wanted { get; init; } = static () => true;

    /// During the first count: the share of the bytes to read that has been read, 0…1.
    public Action<double>? Progress { get; init; }

    /// During the first count, or a pass with SaveBytes of files new to it: the index is whole between two files, save it now.
    public Action? Checkpoint { get; init; }

    /// The sums changed.
    public bool Changed { get; private set; }

    /// Anything in the index changed (the sums or a file's state): it wants saving.
    public bool Dirty { get; private set; }

    /// Wanted said no before every file was read.
    public bool Stopped { get; private set; }

    /// No log folder was found.
    public bool NoLogs => roots.Count == 0;

    public int FilesRead { get; private set; }
    public long BytesRead { get; private set; }

    /// The listing this pass started from (Look's print); null when a folder couldn't be listed whole.
    public TokenPrint? Print { get; private set; }

    /// A file or a name file couldn't be read: the next pass tries it again, whatever the listing says.
    public bool Missed { get; private set; }

    /// A file as the folder listing tells it (Mtime: UTC ticks). Wal: an Antigravity database's -wal (Run adds it to its
    /// .db; Path is the .db's).
    private readonly record struct Found(string Path, long Size, long Mtime, TokenSource Source, bool Zst, bool Wal = false);

    /// The log folders of these accounts ((Kind "claude" or "chatgpt", home folder)) and the Antigravity folders
    /// (AntigravityLog.Folders) that are there, each once by its real path (a folder reached through a link is the
    /// folder it leads to).
    public static List<(TokenSource Source, string Folder)> Roots(IEnumerable<(string Kind, string Home)> homes, IEnumerable<string>? antigravity = null)
    {
        var list = new List<(TokenSource, string)>();
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(TokenSource source, string folder)
        {
            if (!Directory.Exists(folder)) return;
            string real = Path.TrimEndingDirectorySeparator(RealPath.Final(folder) ?? Path.GetFullPath(folder));
            if (known.Add(real)) list.Add((source, real));
        }
        foreach (var (kind, home) in homes)
        {
            bool codex = kind == "chatgpt";
            foreach (string sub in codex ? new[] { "sessions", "archived_sessions" } : ["projects"])
                Add(codex ? TokenSource.Codex : TokenSource.Claude, Path.Combine(home, sub));
        }
        foreach (string folder in antigravity ?? []) Add(TokenSource.Antigravity, folder);
        return list;
    }

    /// How the index knows a file: a Claude Code log by its path, a Codex rollout by its thread's uuid ("x|<uuid>"), an
    /// Antigravity conversation by its file's name, its uuid ("a|<uuid>"; its -wal is known as the same).
    public static string Id(TokenSource source, string path)
    {
        string name = Path.GetFileName(path);
        switch (source)
        {
            case TokenSource.Codex:
                name = name.EndsWith(".zst", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
                name = name.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase) ? name[..^6] : name;
                return "x|" + (name.Length >= 36 ? name[^36..] : name);
            case TokenSource.Antigravity:
                name = name.EndsWith(WalTail, StringComparison.OrdinalIgnoreCase) ? name[..^WalTail.Length] : name;
                return "a|" + (name.EndsWith(".db", StringComparison.OrdinalIgnoreCase) ? name[..^3] : name);
            default:
                return path;
        }
    }

    /// The tail of SQLite's write-ahead log beside a database.
    private const string WalTail = "-wal";

    /// The print of the logs as they are now (TokenPrint), the way Run lists them; null when a folder couldn't be listed.
    public static TokenPrint? Look(IReadOnlyList<(TokenSource Source, string Folder)> roots)
    {
        var print = new TokenPrint();
        try
        {
            foreach (var root in roots)
                foreach (var f in Files(root)) print.Add(f.Path, f.Size, f.Mtime);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        AddNames(ref print, roots);
        return print;
    }

    /// The Codex name files as they are (ReadNames reads them again when they change).
    private static void AddNames(ref TokenPrint print, IReadOnlyList<(TokenSource Source, string Folder)> roots)
    {
        foreach (string path in NameFiles(roots))
        {
            var info = new FileInfo(path);
            bool there = info.Exists;
            print.Add(path, there ? info.Length : -1, there ? info.LastWriteTimeUtc.Ticks : 0);
        }
    }

    /// Each Codex home's session_index.jsonl, beside its sessions folders.
    private static IEnumerable<string> NameFiles(IReadOnlyList<(TokenSource Source, string Folder)> roots) =>
        roots.Where(r => r.Source == TokenSource.Codex).Select(r => Path.GetDirectoryName(r.Folder)).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(home => Path.Combine(home, "session_index.jsonl"));

    public void Run()
    {
        var clock = Stopwatch.StartNew();
        var present = new Dictionary<string, Found>(StringComparer.OrdinalIgnoreCase);
        var print = new TokenPrint();
        bool listed = true;
        var whole = new List<string>(roots.Count); // the roots listed through, each ending in a separator
        foreach (var root in roots)
            try
            {
                foreach (var f in Files(root))
                {
                    print.Add(f.Path, f.Size, f.Mtime);
                    string id = Id(f.Source, f.Path);
                    if (f.Source == TokenSource.Antigravity)
                    {
                        Join(present, id, f);
                        continue;
                    }
                    // the same thread twice (being compressed or moved): the plain file, else the newer one
                    if (present.TryGetValue(id, out var had) && (had.Zst == f.Zst ? had.Mtime >= f.Mtime : f.Zst)) continue;
                    present[id] = f;
                }
                whole.Add(Path.EndsInDirectorySeparator(root.Folder) ? root.Folder : root.Folder + Path.DirectorySeparatorChar);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                listed = false;
                Log.Error("token count: " + root.Folder, e); // gone while listed: its files are met next pass
            }
        AddNames(ref print, roots); // before reading: a name file written meanwhile changes the next print
        Print = listed ? print : null;

        // a file is gone when its root was listed through without it; one under a root this pass lacks (an account or
        // T3 switched off for a while, a folder that couldn't be listed) keeps its place for when the root is back
        foreach (string gone in index.Files.Where(e => !present.ContainsKey(e.Key) && whole.Exists(r => e.Value.Path.StartsWith(r, StringComparison.OrdinalIgnoreCase)))
            .Select(e => e.Key).ToList())
        {
            index.Files.Remove(gone); // its sums stay
            Dirty = true;
        }

        var work = new List<(string Id, TokenFile File, Found Found)>();
        foreach (var (id, f) in present)
        {
            if (f.Wal) continue; // a -wal with no database left: nothing to open (what was counted stays)
            index.Files.TryGetValue(id, out var state);
            if (f.Zst)
            {
                // compressed after it was read: what was counted stays, the rest is not read
                if (state is not null && !SamePath(state.Path, f.Path))
                {
                    (state.Path, state.Size, state.Mtime) = (f.Path, f.Size, f.Mtime);
                    Dirty = true;
                }
                continue;
            }
            if (state is null)
            {
                work.Add((id, new TokenFile { Path = f.Path, Thread = f.Source == TokenSource.Codex ? id[2..] : null }, f));
                continue;
            }
            if (!SamePath(state.Path, f.Path))
            {
                Dirty = true;
                state.Path = f.Path;
                if (state.Mtime == f.Mtime)
                {
                    state.Size = f.Size; // moved, not written to
                    continue;
                }
            }
            else if (state.Size == f.Size && state.Mtime == f.Mtime) continue;
            if (f.Source == TokenSource.Antigravity)
            {
                work.Add((id, state, f)); // a database changes in place, at any size: read whole (Offset stays 0)
                continue;
            }
            if (f.Size < state.Offset) state.Restart();
            if (f.Size == state.Offset)
            {
                (state.Size, state.Mtime) = (f.Size, f.Mtime);
                Dirty = true;
                continue;
            }
            work.Add((id, state, f));
        }
        work.Sort((a, b) => b.Found.Mtime.CompareTo(a.Found.Mtime));

        bool first = !index.Complete;
        // a large new log folder after the first count (an account added, T3 linked) is saved as it goes too, so a pass
        // broken off there need not read it all again
        bool checkpoints = first || work.Where(w => !index.Files.ContainsKey(w.Id)).Sum(w => w.Found.Size) >= SaveBytes;
        long toRead = Math.Max(1, work.Sum(w => w.Found.Size - w.File.Offset));
        var lines = new LogLines();
        var asked = -AskEvery; // the first file asks at once
        var saved = clock.Elapsed;
        long savedBytes = 0;
        foreach (var (id, state, f) in work)
        {
            if (clock.Elapsed - asked >= AskEvery)
            {
                asked = clock.Elapsed;
                if (!Wanted())
                {
                    Stopped = true;
                    break;
                }
                if (first) Progress?.Invoke(Math.Min(1, (double)(lines.Bytes + databases) / toRead));
            }
            Read(id, state, f, lines);
            if (checkpoints && Checkpoint is not null && (clock.Elapsed - saved >= SaveEvery || lines.Bytes + databases - savedBytes >= SaveBytes))
            {
                index.Roll();
                Checkpoint();
                (saved, savedBytes) = (clock.Elapsed, lines.Bytes + databases);
            }
        }
        BytesRead = lines.Bytes + databases;
        if (!Stopped || codexRead) ReadNames(); // a pass stopped after a rollout too: the next one may not read it
        if (!Stopped && !index.Complete)
        {
            index.Complete = true;
            Dirty = true;
        }
        index.Roll();
    }

    /// Reads one file from its offset into the index; a file that can't be read now is tried again next pass (what was
    /// counted of it stays counted once: its keys are known). A Claude Code call whose line names no session goes to
    /// the session the file is named after (<uuid>.jsonl), else to none; a call of that session is in its own log
    /// (TokenCall.Own). A title line names its session; in a file named after another session it is a resumed or forked
    /// copy of an older title and is passed over (it would undo a newer one). A rollout's session_meta describes its
    /// thread once the file is read.
    private void Read(string id, TokenFile state, Found f, LogLines lines)
    {
        if (f.Source == TokenSource.Antigravity)
        {
            ReadConversation(id, state, f);
            return;
        }
        bool codex = f.Source == TokenSource.Codex;
        var written = new DateTime(f.Mtime, DateTimeKind.Utc);
        string? named = codex ? null : UuidName(f.Path);
        var strings = codex ? null : new ClaudeLog.Strings();
        try
        {
            long offset = lines.Read(f.Path, state.Offset, (line, at) =>
            {
                TokenCall call;
                if (codex)
                {
                    if (CodexLog.Parse(line, state, at) is not { } read) return;
                    call = read;
                }
                else if (ClaudeLog.Parse(line, strings) is { } read)
                    call = named is not null && (read.Session is null || read.Session == named) ? read with { Session = named, Own = true } : read;
                else
                {
                    if (line.Length <= TitleLineMost && line.IndexOf("-title\""u8) >= 0 && ClaudeLog.Title(line) is { } t && (t.Session ?? named) is { } session
                        && (named is null || session == named) && index.Title("claude", session, t.Title, t.Custom, written)) Changed = true;
                    return;
                }
                Count(call);
            });
            (state.Offset, state.Size, state.Mtime) = (offset, f.Size, f.Mtime);
            if (state.Met)
            {
                if (index.Describe("codex", state.Thread!, state.Parent, state.Folder, state.Bloom, written)) Changed = true;
                (state.Met, state.Parent, state.Folder, state.Bloom) = (false, null, null, false);
            }
            index.Files[id] = state;
            Dirty = true;
            FilesRead++;
            if (codex) codexRead = true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Missed = true;
            Log.Error("token count: " + Path.GetFileName(f.Path), e);
        }
        finally
        {
            index.EndFile();
        }
    }

    /// A call into the index, marked Long when its prompt is over its price's LongAbove.
    private void Count(TokenCall call)
    {
        if (TokenPrices.IsLong(call.Provider, call.Model, call.Counts)) call = call with { Variant = call.Variant | TokenVariant.Long };
        if (index.Add(call)) Changed = true;
    }

    /// The bytes of the Antigravity databases read whole this pass (the share read counts them as read).
    private long databases;

    /// Reads one Antigravity conversation whole into the index (AntigravityLog). One Antigravity holds is tried again
    /// next pass; one that is damaged, or whose blobs can't be read, counts nothing until it changes (logged).
    private void ReadConversation(string id, TokenFile state, Found f)
    {
        try
        {
            foreach (var call in AntigravityLog.Read(f.Path) ?? []) Count(call);
            Done();
        }
        catch (InvalidDataException e) when (!Native.SystemSqlite.InUse(e))
        {
            Log.Error("token count: " + Path.GetFileName(f.Path), e);
            Done();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Missed = true;
            Log.Error("token count: " + Path.GetFileName(f.Path), e);
        }
        finally
        {
            index.EndFile();
        }

        void Done()
        {
            (state.Offset, state.Size, state.Mtime) = (0, f.Size, f.Mtime);
            index.Files[id] = state;
            Dirty = true;
            FilesRead++;
            databases += f.Size;
        }
    }

    /// An Antigravity file met in the listing, into `present`: a -wal joins its database (sizes added, the later time),
    /// read as one; a conversation of the same uuid in another folder is left (its calls carry the same keys).
    private static void Join(Dictionary<string, Found> present, string id, Found f)
    {
        var db = f.Wal ? f with { Path = f.Path[..^WalTail.Length] } : f;
        if (!present.TryGetValue(id, out var had)) present[id] = db;
        else if (SamePath(had.Path, db.Path)) present[id] = had with { Size = had.Size + db.Size, Mtime = Math.Max(had.Mtime, db.Mtime), Wal = had.Wal && db.Wal };
    }

    /// The longest line looked at for a session title (Claude Code writes them short, its type first).
    private const int TitleLineMost = 4096;

    /// The most read of a session_index.jsonl: its last part, where the newest names are.
    public const int NamesMost = 1 << 20;

    /// The session_index.jsonl files read, as they were (size, UTC ticks): read again when they change or a pass read
    /// a rollout, stopped or not (a thread new to the index may have been named since); one not read is forgotten. The
    /// counting thread's only.
    private static readonly Dictionary<string, (long Size, long Mtime)> namesRead = new(StringComparer.OrdinalIgnoreCase);

    private bool codexRead;

    /// The Codex thread names next to the sessions folders (<home>\session_index.jsonl, the last line of an id wins)
    /// given to the threads the index has; a name of a thread it has not met is left (the pass that reads its rollout
    /// reads the names again).
    private void ReadNames()
    {
        foreach (string path in NameFiles(roots))
        {
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists) continue;
                var now = (info.Length, info.LastWriteTimeUtc.Ticks);
                if (!codexRead && namesRead.TryGetValue(path, out var had) && had == now) continue;
                var names = new Dictionary<string, string>(StringComparer.Ordinal);
                using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    long from = Math.Max(0, file.Length - NamesMost);
                    file.Position = from;
                    int length = (int)(file.Length - from);
                    using var bytes = PooledBytes.Read(file, length);
                    if (bytes.Got.Length < length) throw new EndOfStreamException(); // cut short while read: the next pass
                    var rest = bytes.Got;
                    if (from > 0) rest = rest[(rest.IndexOf((byte)'\n') + 1)..]; // a line cut by the start: none
                    while (rest.Length > 0)
                    {
                        int end = rest.IndexOf((byte)'\n');
                        var line = end < 0 ? rest : rest[..end];
                        rest = end < 0 ? [] : rest[(end + 1)..];
                        if (CodexLog.Name(line) is { Name: { } name } n) names[n.Id] = name;
                    }
                }
                foreach (var (id, name) in names)
                    if (index.Title("codex", id, name, custom: true, info.LastWriteTimeUtc, onlyKnown: true)) Changed = Dirty = true;
                namesRead[path] = now;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Missed = true;
                namesRead.Remove(path); // read by the next pass, whatever it reads
                Log.Error("token count: " + path, e);
            }
        }
    }

    /// A Claude Code log named after its session (<uuid>.jsonl): the uuid; null for any other name.
    private static string? UuidName(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        return Guid.TryParseExact(name, "D", out _) ? name : null;
    }

    private static bool SamePath(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// The root's log files: *.jsonl for Claude Code, rollout-*.jsonl[.zst] for Codex, *.db and *.db-wal for Antigravity;
    /// no folder that is a link is gone into.
    private static FileSystemEnumerable<Found> Files((TokenSource Source, string Folder) root)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true };
        var source = root.Source;
        var files = new FileSystemEnumerable<Found>(root.Folder,
            (ref FileSystemEntry e) => new Found(e.ToFullPath(), e.Length, e.LastWriteTimeUtc.UtcTicks, source, e.FileName.EndsWith(".zst", StringComparison.OrdinalIgnoreCase),
                e.FileName.EndsWith(WalTail, StringComparison.OrdinalIgnoreCase)), options);
        files.ShouldIncludePredicate = source switch
        {
            TokenSource.Codex => (ref FileSystemEntry e) => !e.IsDirectory && e.FileName.StartsWith("rollout-", StringComparison.OrdinalIgnoreCase)
                && (e.FileName.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase) || e.FileName.EndsWith(".jsonl.zst", StringComparison.OrdinalIgnoreCase)),
            TokenSource.Antigravity => (ref FileSystemEntry e) => !e.IsDirectory
                && (e.FileName.EndsWith(".db", StringComparison.OrdinalIgnoreCase) || e.FileName.EndsWith(".db" + WalTail, StringComparison.OrdinalIgnoreCase)),
            _ => (ref FileSystemEntry e) => !e.IsDirectory && e.FileName.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase),
        };
        return files;
    }

    /// The calling thread's disk and memory priority lowered for the pass (on) and back after it (off); its CPU priority
    /// is the thread's own (ThreadPriority.Lowest).
    public static void Background(bool on) => SetThreadPriority(GetCurrentThread(), on ? BackgroundBegin : BackgroundEnd);

    private const int BackgroundBegin = 0x00010000, BackgroundEnd = 0x00020000; // THREAD_MODE_BACKGROUND_BEGIN / _END

    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentThread();
    [DllImport("kernel32.dll")] private static extern bool SetThreadPriority(IntPtr thread, int priority);
}
