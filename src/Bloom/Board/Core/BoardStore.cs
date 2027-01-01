using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Bloom.Core;

namespace Bloom.Board.Core;

/// Where boards are kept: boards\<id>\ (board.json + ops.jsonl + assets\ + thumbs\) under Bloom's local data, or a
/// folder the user picked (linked in the index), and boards\index.json listing them all for the launcher.
internal sealed class BoardStore
{
    public const int DefaultCompactionThreshold = 200;
    public const string BoardFileName = "board.json";
    public const string OpsFileName = "ops.jsonl";
    public const string IndexFileName = "index.json";

    private static readonly UTF8Encoding Utf8 = new(false);

    private readonly object gate = new();
    private readonly HashSet<string> passwordNotices = new(StringComparer.Ordinal);
    private List<BoardIndexEntry>? index;

    /// `rootDir` null: Bloom's boards folder (Paths.InLocal("boards"), which follows --data).
    public BoardStore(string? rootDir = null)
    {
        RootDir = Path.GetFullPath(rootDir ?? Paths.InLocal("boards"));
        Directory.CreateDirectory(RootDir);
    }

    public string RootDir { get; }

    /// After this many ops in ops.jsonl the board is written to board.json and the log started again.
    public int CompactionThreshold { get; init; } = DefaultCompactionThreshold;

    public string IndexPath => Path.Combine(RootDir, IndexFileName);

    // An imported board closes and opens again before the owner sees it. Keep the notice until its page is shown.
    internal void NotePasswordCleanup(string id)
    {
        lock (gate) passwordNotices.Add(id);
    }

    internal bool TakePasswordNotice(string id)
    {
        lock (gate) return passwordNotices.Remove(id);
    }

    public static string NewId() => Guid.NewGuid().ToString("N");

    /// A board id is a folder name: ASCII letters, digits, '-' and '_' only.
    public static bool IsValidId(string? id) => id is { Length: > 0 and <= 64 } && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    /// The boards, latest first.
    public List<BoardIndexEntry> List()
    {
        lock (gate)
            return [.. Index().OrderByDescending(e => e.UpdatedAt).ThenBy(e => e.Id, StringComparer.Ordinal).Select(Copy)];
    }

    public BoardIndexEntry? Find(string id)
    {
        lock (gate)
            return Index().Find(e => e.Id == id) is { } entry ? Copy(entry) : null;
    }

    /// The folder a board is kept in: its linked folder, or boards\<id>.
    public string BoardDir(string id)
    {
        if (!IsValidId(id)) throw new ArgumentException("not a board id", nameof(id));
        return Find(id)?.LinkedPath ?? Path.Combine(RootDir, id);
    }

    /// A new, empty board, in boards\<id> or in `folder` (linked in the index).
    public BoardSession CreateBoard(string title, string actorId, string? folder = null)
    {
        string id = NewId();
        string dir = folder is null ? Path.Combine(RootDir, id) : Path.GetFullPath(folder);
        if (File.Exists(Path.Combine(dir, BoardFileName)) || File.Exists(Path.Combine(dir, OpsFileName)))
            throw new IOException("a board is already kept in " + dir);
        Directory.CreateDirectory(dir);
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var doc = new BoardDoc { Meta = new BoardMeta { Id = id, Title = title ?? "", CreatedAt = now, UpdatedAt = now } };
        string hash = WriteDoc(dir, doc);
        UpdateIndex(doc, dir);
        return new BoardSession(this, dir, doc, [], actorId, hash);
    }

    /// Opens a listed board: board.json, then the ops logged after it.
    public BoardSession OpenBoard(string id, string actorId)
    {
        string dir = BoardDir(id);
        if (!File.Exists(Path.Combine(dir, BoardFileName))) throw new FileNotFoundException("the board is not there", Path.Combine(dir, BoardFileName));
        return OpenDir(dir, actorId, id);
    }

    /// Lists a board kept in a folder the user picked (synced, on another drive), so it opens like the others.
    public BoardIndexEntry LinkCustomFolder(string folder)
    {
        string dir = Path.GetFullPath(folder);
        var reducer = new BoardReducer(ReadDoc(dir));
        reducer.ApplyAll(ReadOps(dir));
        if (!IsValidId(reducer.BoardId)) throw new InvalidDataException("the board in " + dir + " has no usable id");
        return UpdateIndex(reducer.Snapshot(), dir);
    }

    /// Takes the board out of the index; its folder stays.
    public bool Unlist(string id)
    {
        lock (gate)
        {
            var list = Index(writing: true);
            if (list.RemoveAll(e => e.Id == id) == 0) return false;
            SaveIndex(list);
            return true;
        }
    }

    /// Puts an entry Unlist took out back in the index, as it was.
    public void Relist(BoardIndexEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        lock (gate)
        {
            var list = Index(writing: true);
            list.RemoveAll(e => e.Id == entry.Id);
            list.Add(Copy(entry));
            SaveIndex(list);
        }
    }

    /// Exports a listed board to a .bloomboard file.
    public void ExportPackage(string id, string zipPath) => BoardPackage.Export(BoardDir(id), zipPath, id);

    /// Imports a .bloomboard as a new board in boards\; a board id already here gets a new one.
    public BoardSession ImportPackage(string zipPath, string actorId)
    {
        string staging = Path.Combine(RootDir, ".import-" + NewId());
        BoardDoc doc = BoardPackage.Import(zipPath, staging, out bool removedPasswords); // leaves nothing behind when it fails
        try
        {
            string id = doc.Meta.Id;
            if (!IsValidId(id) || Find(id) is not null || Directory.Exists(Path.Combine(RootDir, id)))
            {
                id = NewId();
                doc.Meta.Id = id;
                WriteDoc(staging, doc);
            }
            string dir = Path.Combine(RootDir, id);
            Directory.Move(staging, dir);
            var session = OpenDir(dir, actorId, id);
            UpdateIndex(session.Snapshot(), dir);
            if (removedPasswords) NotePasswordCleanup(id);
            return session;
        }
        catch
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
            throw;
        }
    }

    private BoardSession OpenDir(string dir, string actorId, string id)
    {
        var doc = ReadDoc(dir, id, out byte[] bytes);
        string hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
        return new BoardSession(this, dir, doc, ReadOps(dir, preserveBroken: true), actorId, hash);
    }

    /// Puts the board's title, time and card count in the index; a board outside boards\<id> is linked by its folder.
    internal BoardIndexEntry UpdateIndex(BoardDoc doc, string dir)
    {
        string id = doc.Meta.Id;
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir));
        bool inRoot = string.Equals(full, Path.Combine(RootDir, id), StringComparison.OrdinalIgnoreCase);
        lock (gate)
        {
            var list = Index(writing: true);
            var entry = list.Find(e => e.Id == id);
            if (entry is null)
            {
                entry = new BoardIndexEntry { Id = id };
                list.Add(entry);
            }
            entry.Title = doc.Meta.Title;
            entry.UpdatedAt = doc.Meta.UpdatedAt;
            entry.ItemCount = doc.Items.Count(i => i.DeletedAt is null);
            entry.LinkedPath = inRoot ? null : full;
            SaveIndex(list);
            return Copy(entry);
        }
    }

    /// board.json of the board in `dir`.
    internal static BoardDoc ReadDoc(string dir, string? expectedId = null) => ReadDoc(dir, expectedId, out _);

    private static BoardDoc ReadDoc(string dir, string? expectedId, out byte[] bytes)
    {
        string file = Path.Combine(dir, BoardFileName);
        bytes = Json.ReadRetrying(() => File.ReadAllBytes(file));
        try
        {
            var doc = Json.Deserialize<BoardDoc>(bytes, Json.StoreOptions) ?? throw new InvalidDataException(file + " is empty");
            if (doc.Version != BoardDoc.CurrentVersion)
                throw new InvalidDataException(file + " has an unsupported board layout");
            if (doc.Meta is null || (expectedId is not null && doc.Meta.Id != expectedId))
                throw new InvalidDataException(file + " does not contain the expected board");
            return doc;
        }
        catch (JsonException e)
        {
            throw new InvalidDataException(file + " is not a board", e);
        }
    }

    /// Written whole or not at all.
    internal static string WriteDoc(string dir, BoardDoc doc, string? expected = null)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(doc, Json.Options);
        string file = Path.Combine(dir, BoardFileName);
        AtomicFile.WriteBytes(file, bytes, durable: true, publish: expected is null ? null : staging => ReplaceSnapshot(staging, file, expected));
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    // The log handle excludes other sessions. A sync program need not respect it: check again after
    // staging and keep the exact displaced bytes if it won the race even after the last comparison.
    internal static void ReplaceSnapshot(string staging, string file, string expected)
    {
        if (BoardAssets.HashFile(file) != expected) throw new IOException("The board changed on disk.");
        string prior = file + "." + NewId() + ".previous";
        File.Replace(staging, file, prior);
        if (BoardAssets.HashFile(prior) != expected)
        {
            StoreIssue.Report(file, copy: prior);
            throw new IOException("The board changed on disk.");
        }
        try { File.Delete(prior); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Error("board snapshot cleanup", e); }
    }

    /// The ops logged after board.json; a line cut short by a crash is skipped. Read without holding up a session that
    /// is adding to the log meanwhile.
    internal static List<BoardOp> ReadOps(string dir, bool preserveBroken = false)
    {
        string file = Path.Combine(dir, OpsFileName);
        var ops = new List<BoardOp>();
        bool broken = false;
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Utf8);
            while (reader.ReadLine() is { } line)
                if (BoardJson.ParseOp(line) is { } op) ops.Add(op);
                else if (!string.IsNullOrWhiteSpace(line)) broken = true;
        }
        catch (FileNotFoundException) { return ops; }
        // Even an op this build cannot read should be recoverable after the next compaction clears the log.
        if (broken && preserveBroken && !StoreIssue.KeepBroken(file)) throw new IOException("cannot keep the damaged board log");
        return ops;
    }

    private List<BoardIndexEntry> Index(bool writing = false)
    {
        if (index is not null) return index;
        try
        {
            var read = Json.Deserialize<List<BoardIndexEntry>>(Json.ReadRetrying(() => File.ReadAllBytes(IndexPath))) ?? throw new JsonException("null board index");
            if (read.RemoveAll(e => e is null || !IsValidId(e.Id)) > 0 && !StoreIssue.KeepBroken(IndexPath))
            {
                if (writing) throw new IOException("cannot keep the damaged board index");
                return read;
            }
            index = read;
        }
        catch (FileNotFoundException) { /* first use */ }
        catch (JsonException)
        {
            if (!StoreIssue.KeepBroken(IndexPath))
            {
                if (writing) throw new IOException("cannot keep the damaged board index");
                return Rebuild();
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A directory scan cannot recover links to custom folders. Never cache it or save over a held index.
            StoreIssue.Report(IndexPath);
            if (writing) throw;
            return Rebuild();
        }
        if (index is null)
        {
            var rebuilt = Rebuild();
            if (!writing)
                try { SaveIndex(rebuilt); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return rebuilt; }
            index = rebuilt;
        }
        foreach (var entry in index) entry.UpdatedAt = Hlc.KnownMillis(entry.UpdatedAt);
        return index;
    }

    /// The index made again from the folders in boards\ (it is only a cache of them).
    private List<BoardIndexEntry> Rebuild()
    {
        var list = new List<BoardIndexEntry>();
        foreach (string dir in Directory.EnumerateDirectories(RootDir))
        {
            string name = Path.GetFileName(dir);
            if (name.StartsWith('.') || !File.Exists(Path.Combine(dir, BoardFileName))) continue;
            try
            {
                var meta = ReadDoc(dir).Meta;
                if (!IsValidId(meta.Id) || list.Exists(e => e.Id == meta.Id)) continue;
                list.Add(new BoardIndexEntry { Id = meta.Id, Title = meta.Title, UpdatedAt = meta.UpdatedAt, LinkedPath = string.Equals(meta.Id, name, StringComparison.Ordinal) ? null : dir });
            }
            catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                Log.Error("board index " + name, e);
            }
        }
        return list;
    }

    private void SaveIndex(List<BoardIndexEntry> list)
    {
        try { AtomicFile.WriteBytes(IndexPath, JsonSerializer.SerializeToUtf8Bytes(list, Json.Options), durable: true); }
        catch
        {
            index = null; // do not later commit an Unlist or a Relist which its caller saw fail
            StoreIssue.Report(IndexPath, writing: true);
            throw;
        }
    }

    private static BoardIndexEntry Copy(BoardIndexEntry e) =>
        new() { Id = e.Id, Title = e.Title, UpdatedAt = e.UpdatedAt, ItemCount = e.ItemCount, LinkedPath = e.LinkedPath };
}
