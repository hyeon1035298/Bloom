using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Bloom.Core;

/// Settings to and from one file (a zip, not encrypted): the settings, favorites (with their drawn icons), Bloom-only app
/// names, the results hidden from the search, quick searches, own commands, recent colours, notes, waiting timers and what
/// the search learned (what was opened how often, and picked for what was typed), plus a small manifest. Sign-ins, API keys
/// and the clipboard history stay on this PC. The AI chats go only into Bloom's own copies (AutoBackup). Importing keeps a
/// copy of what it replaces in backups\<time> next to the data.
internal static class SettingsTransfer
{
    /// The files that travel, in the data folder.
    private static readonly Dictionary<string, Type> Stores = new()
    {
        ["settings.json"] = typeof(Settings),
        [HomeBook.File] = typeof(HomeBook.Book),
        ["usage.json"] = typeof(Usage),
        ["learned.json"] = typeof(QueryMemory),
        ["favorites.json"] = typeof(Favorites),
        ["names.json"] = typeof(AppNames),
        ["hidden.json"] = typeof(HiddenResults),
        ["quicklinks.json"] = typeof(Search.Quicklinks),
        ["usercommands.json"] = typeof(Search.UserCommands),
        ["timers.json"] = typeof(Timers),
        ["notes.json"] = typeof(Notes),
        ["colors.json"] = typeof(ColorBook),
    };
    public static readonly string[] Files = Stores.Keys.ToArray();
    private const int MaxEntryBytes = 64 * 1024 * 1024;

    // A damaged letter must not silently become a replacement character in a backup or in a newer
    // imported note, even in a file with a byte order mark.
    private static string ReadText(Func<Stream> open)
    {
        try { return Json.ReadStrictText(open); }
        catch (DecoderFallbackException e) { throw new InvalidDataException("invalid settings text", e); }
    }

    /// Settings that belong to this PC, not to the person: they keep their local value on import.
    // AI accounts: sign-in folders on this PC. permissions (and the old apiFileTools switch they replaced) and the MCP
    // servers and files switched on (mcpOn, mcpFiles) decide what the AI may do on THIS PC and which programs of it run: a
    // file from elsewhere keeps none of them (a settings file must not be able to turn an approval off or a server on), and
    // an export leaves them out. The add-ons switched on (addonsOn) and their accepted notices (addonsConfirmed) likewise:
    // an add-on runs a separate program that loads code into explorer, and only a switch flipped on this PC starts it.
    // The mini player's programs (foobarPath, musicBeePath) are run when a song plays, and JRiver's address and user get
    // the password stored on this PC: a file from elsewhere must not point either somewhere else. winKeyAdmin says whether
    // the Win-key helper is installed here: a file from a PC without it would stop this PC's helper. captureFolder is a
    // folder of this PC. Consent to send a capture and a connected project's id stay here too.
    // Tool access includes disabled groups and whole providers. T3 routes new chats through its own permissions.
    // A different PC cannot opt this one into collecting the clipboard, learning searches, keeping copies of
    // chats, watching notices or writing usage for other programs. Keep the retention time in both its forms:
    // on load an older file's day count would otherwise replace this PC's minutes.
    internal static readonly string[] Local =
    [
        "captureFolder", "claudePath", "codexPath", "ompPath", "agyPath", "onboarded", "tutorialSeen", "aiAccounts", "claudeChatAccount", "gptChatAccount",
        "permissions", "apiFileTools", "aiTools", "aiToolsGpt", "aiToolsApi", "aiToolsOmp", "aiToolsOff", "mcpOn", "mcpFiles", "addonsOn", "addonsConfirmed",
        "foobarPath", "musicBeePath", "jriverAddress", "jriverUser", "winKeyAdmin", "lensConsent", "t3Link", "aiViaT3", "usageFromT3", "t3Project", "t3Pick",
        "autoBackup",
        "clipHistory", "clipSkipApps", "clipKeepMinutes", "clipKeepDays", "learnQueries", "bookmarkFolders",
        "notices", "noticeWindows", "noticeApprove", "exportUsage", "chatGptUsage",
    ];

    private const string Manifest = "bloom-settings.json";

    private static InvalidDataException Invalid(string text)
    {
        var error = new InvalidDataException(text);
        error.Data["BloomCopy"] = text;
        return error;
    }

    public static string SuggestedName() => Tr($"Bloom 설정 {DateTime.Now:yyyy-MM-dd}.zip", $"Bloom Settings {DateTime.Now:yyyy-MM-dd}.zip");

    private const string ChatGroups = "chat-groups.json", ChatFolder = "chats";

    /// The AI chats' files in the data folder: the groups and one file per conversation.
    internal static IEnumerable<FileInfo> ChatFiles()
    {
        var groups = new FileInfo(Paths.In(ChatGroups));
        if (groups.Exists) yield return groups;
        var folder = new DirectoryInfo(Paths.In(ChatFolder));
        if (!folder.Exists) yield break;
        foreach (var chat in folder.EnumerateFiles("*.json")) yield return chat;
    }

    private static int AddChats(ZipArchive zip)
    {
        int skipped = 0;
        foreach (var file in ChatFiles())
        {
            byte[] text;
            try
            {
                text = Json.ReadRetrying(() => File.ReadAllBytes(file.FullName));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log.Error("chat left out of the backup " + file.Name, e); // one that can't be read keeps none of the others out
                skipped++;
                continue;
            }
            using var entry = zip.CreateEntry(file.Name == ChatGroups ? ChatGroups : ChatFolder + "/" + file.Name, CompressionLevel.Optimal).Open();
            entry.Write(text);
        }
        return skipped;
    }

    /// Read just the directory. The caller opens only the conversations it needs, one at a time.
    internal static (IEnumerable<ZipArchiveEntry> Chats, ZipArchiveEntry? Groups) ReadChats(ZipArchive zip) =>
        (zip.Entries.Where(e => e.Name.Length > 0 && e.FullName == ChatFolder + "/" + e.Name), zip.GetEntry(ChatGroups));

    /// Writes the current settings (flush them first) into `path`, `chats`: the AI chats too; returns how many stores went in.
    public static int Export(string path, string version, bool chats = false, bool overwrite = true) =>
        Export(path, version, chats, overwrite, out _);

    internal static int Export(string path, string version, bool chats, bool overwrite, out int skippedChatFiles)
    {
        var included = new JsonArray();
        int skipped = 0;
        AtomicFile.Write(path, stream =>
        {
            using var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
            foreach (string f in Files)
            {
                string? text = ReadLocal(f);
                if (text is null) continue;
                CheckStore(f, text);
                if (f == "settings.json")
                {
                    var settings = JsonNode.Parse(text)!.AsObject();
                    // this PC's own values stay out of the file (import keeps the local ones anyway): CLI paths, AI account folders and e-mails
                    RemoveLocal(settings);
                    text = settings.ToJsonString(Json.Options);
                }
                if (Encoding.UTF8.GetByteCount(text) > MaxEntryBytes) throw TooLarge();
                using var sw = new StreamWriter(zip.CreateEntry(f, CompressionLevel.Optimal).Open());
                sw.Write(text);
                included.Add(f);
            }
            if (included.Count == 0) throw new InvalidDataException("no settings to export");
            if (chats) skipped = AddChats(zip);
            var manifest = new JsonObject { ["app"] = "Bloom", ["version"] = version, ["exported"] = DateTimeOffset.Now.ToString("o"), ["files"] = included };
            using var w = new StreamWriter(zip.CreateEntry(Manifest).Open());
            w.Write(manifest.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }, overwrite, () => BackupCopy.WithSkipped(path, skipped));
        skippedChatFiles = skipped;
        return included.Count;
    }

    private static string? ReadLocal(string name)
    {
        string file = SavedFile(name);
        try { return Json.ReadRetrying(() => ReadText(() => File.OpenRead(file))); }
        catch (FileNotFoundException) { return null; }
    }

    private static string SavedFile(string name)
    {
        string file = Paths.In(name);
        if (!Json.IsBlocked(file) && !Json.Unwritten(file)) return file;
        var error = new IOException("store not saved: " + name);
        error.Data["BloomCopy"] = Tr("파일을 저장하지 못했습니다. 저장 위치와 권한을 확인하고 다시 시도하세요.", "Could not save the file. Check the destination and permissions, then try again.");
        throw error;
    }

    private static InvalidDataException TooLarge() => Invalid(Tr("설정 파일이 너무 큽니다. 더 작은 Bloom 설정 파일을 선택하세요.", "The settings file is too large. Select a valid Bloom settings file."));

    // The same contract as Load, before a single file is replaced. An object alone is not enough: a list can
    // have the wrong shape or a setting the wrong type.
    private static void CheckStore(string file, string text)
    {
        var value = JsonSerializer.Deserialize(text, Stores[file], Json.StoreOptions);
        if (value is null)
            throw new JsonException("empty store: " + file);
        if (value is HomeBook.Book book && (book.Others is null || !book.Others.All(HomeBook.Valid)))
            throw new JsonException("invalid home page");
    }

    private static void CheckManifest(ZipArchive zip)
    {
        if (zip.GetEntry(Manifest) is not { } m) throw Invalid(Tr("Bloom 설정 파일이 아닙니다. Bloom에서 내보낸 파일을 선택하세요.", "Not a Bloom settings file. Select a file exported from Bloom."));
        if (m.Length > MaxEntryBytes) throw TooLarge();
        if (JsonNode.Parse(ReadText(m.Open), documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false }) is not JsonObject manifest || manifest["app"] is not JsonValue app || !app.TryGetValue<string>(out var name) || name != "Bloom")
            throw Invalid(Tr("Bloom 설정 파일이 아닙니다. Bloom에서 내보낸 파일을 선택하세요.", "Not a Bloom settings file. Select a file exported from Bloom."));
    }

    /// A notes-only restore never has to parse a chat, a timer or the settings from the copy.
    internal static NoteRestore? CompareNotes(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        CheckManifest(zip);
        if (zip.GetEntry("notes.json") is not { } notes) return null;
        if (notes.Length > MaxEntryBytes) throw TooLarge();
        return ImportJoin.CompareNotes(ReadLocal("notes.json"), ReadText(notes.Open));
    }

    /// The safety copy runs off the UI thread. If a note changed meanwhile, show the comparison again.
    internal static bool NotesCurrent(NoteRestore? comparison) => comparison is null || comparison.Source == ReadLocal("notes.json");

    internal static bool RestoreNotes(NoteRestore comparison)
    {
        if (!NotesCurrent(comparison)) return false;
        if (comparison.Changes) AtomicFile.WriteText(SavedFile("notes.json"), Json.Serialize(comparison.Result), durable: true);
        return true;
    }

    /// Checks `path` and puts its files into the data folder (the app reloads them afterwards). Throws with a message
    /// for the user when the file is not a Bloom settings file; returns the names of the files that were replaced.
    public static List<string> Import(string path) => Import(path, out _);

    /// The same, and what came in from the lists that run things (the message after the import).
    public static List<string> Import(string path, out ImportCounts counts) => Import(path, null, restore: false, out counts);

    /// One of Bloom's own copies (AutoBackup) back in place: as Import, but a note goes back to what the copy has, and
    /// scheduled AI commands run on as they did (they are this PC's own).
    public static List<string> Restore(string path, Action? restoreChats = null) => Import(path, null, restore: true, out _, restoreChats);

    /// An explicit timestamp lets recovery tests exercise same-second imports without depending on wall-clock timing.
    internal static List<string> Import(string path, DateTime? backupTimestamp) => Import(path, backupTimestamp, restore: false, out _);

    private static List<string> Import(string path, DateTime? backupTimestamp, bool restore, out ImportCounts counts, Action? restoreChats = null)
    {
        using var zip = ZipFile.OpenRead(path);
        CheckManifest(zip);

        // read and check everything before anything on disk changes
        var incoming = new Dictionary<string, string>();
        foreach (string f in Files)
        {
            if (zip.GetEntry(f) is not { } e) continue;
            if (e.Length > MaxEntryBytes) throw TooLarge();
            string text = ReadText(e.Open);
            if (JsonNode.Parse(text) is not JsonObject) throw Invalid(Tr("설정 파일 형식이 잘못되었습니다. Bloom에서 내보낸 파일을 선택하세요.", "Invalid settings file format. Select a file exported from Bloom."));
            CheckStore(f, text);
            incoming[f] = text;
        }
        if (incoming.Count == 0) throw Invalid(Tr("설정이 없는 파일입니다. Bloom에서 내보낸 파일을 선택하세요.", "No settings found in this file. Select a file exported from Bloom."));
        if (incoming.TryGetValue("settings.json", out string? settings)) incoming["settings.json"] = KeepLocal(settings);

        // scheduled AI commands come in paused: a file from elsewhere must not make the AI run by itself
        int paused = 0;
        if (!restore && incoming.TryGetValue("usercommands.json", out string? commandsText))
        {
            var commands = (JsonObject)JsonNode.Parse(commandsText)!;
            paused = ImportCounts.PauseScheduled(commands);
            incoming["usercommands.json"] = commands.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        }
        JsonObject? Node(string f) => incoming.TryGetValue(f, out string? t) ? JsonNode.Parse(t) as JsonObject : null;
        counts = ImportCounts.Of(Node("usercommands.json"), Node("favorites.json"), Node("quicklinks.json"), paused);
        if (incoming.TryGetValue("notes.json", out string? notes))
        {
            var (all, came) = ImportJoin.Notes(ReadLocal("notes.json"), notes, restore);
            incoming["notes.json"] = all;
            counts = counts with { Notes = came };
        }
        if (incoming.TryGetValue("timers.json", out string? timers))
            incoming["timers.json"] = ImportJoin.Timers(ReadLocal("timers.json"), timers, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

        // Reload replaces every travelling store in memory, including ones an older archive did not carry.
        // Disposing their savers after a failed flush would discard edits still waiting for a retry.
        foreach (string f in Files) SavedFile(f);
        string backup = Paths.In(Path.Combine("backups", (backupTimestamp ?? DateTime.Now).ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(backup);
        var originals = new HashSet<string>();
        foreach (string f in incoming.Keys)
        {
            string src = Paths.In(f);
            try
            {
                File.Copy(src, Path.Combine(backup, f));
                originals.Add(f);
            }
            catch (FileNotFoundException) { /* no previous file */ }
        }
        var applied = new Stack<string>();
        try
        {
            foreach (var (f, text) in incoming)
            {
                AtomicFile.WriteText(Paths.In(f), text, durable: true);
                applied.Push(f);
            }
            // A read error in the chat entries must not leave the files ahead of the stores still in memory.
            restoreChats?.Invoke();
        }
        catch
        {
            // The live stores still have their old values. Move the originals back without needing free space
            // for another copy. A file that did not exist before the import is kept in the backup folder instead.
            foreach (string f in applied)
            {
                string old = Path.Combine(backup, f);
                try
                {
                    if (originals.Contains(f)) File.Move(old, Paths.In(f), overwrite: true);
                    else File.Move(Paths.In(f), old + ".imported");
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    Log.Error("import rollback " + f, e);
                    StoreIssue.Report(Paths.In(f), writing: true);
                }
            }
            throw;
        }
        return incoming.Keys.ToList();
    }

    /// The imported settings with this PC's own values (CLI paths, first-run state) left as they are here.
    private static string KeepLocal(string imported)
    {
        var node = (JsonObject)JsonNode.Parse(imported)!;
        JsonObject? here = ReadLocal("settings.json") is { } text ? JsonNode.Parse(text) as JsonObject ?? throw new JsonException("invalid local settings") : null;
        RemoveLocal(node);
        foreach (string key in Local)
        {
            string? mine = here?.ContainsKey(key) == true ? key : here?.Select(kv => kv.Key).FirstOrDefault(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase));
            if (mine is not null) node[mine] = here![mine]?.DeepClone();
        }
        return node.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    private static void RemoveLocal(JsonObject settings)
    {
        foreach (string key in settings.Select(p => p.Key).Where(k => Local.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList())
            settings.Remove(key);
    }
}
