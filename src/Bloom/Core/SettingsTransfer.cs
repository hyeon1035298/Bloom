using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Bloom.Core;

/// Settings to and from one file (a zip): the settings, favorites (with their drawn icons), Bloom-only app names, the
/// results hidden from the search, quick searches and recent colours, plus a small manifest. Usage history, clipboard
/// history, AI chats and running timers stay on this PC. Importing keeps a copy of what it replaces in backups\<time>
/// next to the data.
internal static class SettingsTransfer
{
    /// The files that travel, in the data folder.
    public static readonly string[] Files = { "settings.json", "favorites.json", "names.json", "hidden.json", "quicklinks.json", "usercommands.json", "colors.json" };

    /// Settings that belong to this PC, not to the person: they keep their local value on import.
    // AI accounts: sign-in folders on this PC. permissions (and the old apiFileTools switch they replaced) and the MCP
    // servers and files switched on (mcpOn, mcpFiles) decide what the AI may do on THIS PC and which programs of it run: a
    // file from elsewhere keeps none of them (a settings file must not be able to turn an approval off or a server on), and
    // an export leaves them out. The add-ons switched on (addonsOn) and their accepted notices (addonsConfirmed) likewise:
    // an add-on runs a separate program that loads code into explorer, and only a switch flipped on this PC starts it.
    // The mini player's programs (foobarPath, musicBeePath) are run when a song plays, and JRiver's address and user get
    // the password stored on this PC: a file from elsewhere must not point either somewhere else. winKeyAdmin says whether
    // the Win-key helper is installed here: a file from a PC without it would stop this PC's helper. captureFolder is a
    // folder of this PC
    internal static readonly string[] Local = { "captureFolder", "claudePath", "codexPath", "ompPath", "agyPath", "onboarded", "tutorialSeen", "aiAccounts", "claudeChatAccount", "gptChatAccount", "permissions", "apiFileTools", "mcpOn", "mcpFiles", "addonsOn", "addonsConfirmed", "foobarPath", "musicBeePath", "jriverAddress", "jriverUser", "winKeyAdmin" };

    private const string Manifest = "bloom-settings.json";

    private static InvalidDataException Invalid(string text)
    {
        var error = new InvalidDataException(text);
        error.Data["BloomCopy"] = text;
        return error;
    }

    public static string SuggestedName() => Tr($"Bloom 설정 {DateTime.Now:yyyy-MM-dd}.zip", $"Bloom Settings {DateTime.Now:yyyy-MM-dd}.zip");

    /// Writes the current settings (flush them first) into `path`; returns how many files went in.
    public static int Export(string path, string version)
    {
        int n = 0;
        AtomicFile.Write(path, stream =>
        {
            using var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
            foreach (string f in Files)
            {
                string src = Paths.In(f);
                if (!File.Exists(src)) continue;
                if (f == "settings.json" && JsonNode.Parse(File.ReadAllText(src)) is JsonObject settings)
                {
                    // this PC's own values stay out of the file (import keeps the local ones anyway): CLI paths, AI account folders and e-mails
                    RemoveLocal(settings);
                    using var sw = new StreamWriter(zip.CreateEntry(f, CompressionLevel.Optimal).Open());
                    sw.Write(settings.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
                }
                else zip.CreateEntryFromFile(src, f, CompressionLevel.Optimal);
                n++;
            }
            var manifest = new JsonObject { ["app"] = "Bloom", ["version"] = version, ["exported"] = DateTimeOffset.Now.ToString("o"), ["files"] = new JsonArray(Files.Select(f => (JsonNode)f).ToArray()) };
            using var w = new StreamWriter(zip.CreateEntry(Manifest).Open());
            w.Write(manifest.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        });
        return n;
    }

    /// Checks `path` and puts its files into the data folder (the app reloads them afterwards). Throws with a message
    /// for the user when the file is not a Bloom settings file; returns the names of the files that were replaced.
    public static List<string> Import(string path) => Import(path, null);

    /// The same, and what came in from the lists that run things (the message after the import).
    public static List<string> Import(string path, out ImportCounts counts) => Import(path, null, out counts);

    /// An explicit timestamp lets recovery tests exercise same-second imports without depending on wall-clock timing.
    internal static List<string> Import(string path, DateTime? backupTimestamp) => Import(path, backupTimestamp, out _);

    private static List<string> Import(string path, DateTime? backupTimestamp, out ImportCounts counts)
    {
        using var zip = ZipFile.OpenRead(path);
        if (zip.GetEntry(Manifest) is not { } m) throw Invalid(Tr("Bloom 설정 파일이 아닙니다. Bloom에서 내보낸 파일을 선택하세요.", "Not a Bloom settings file. Select a file exported from Bloom."));
        using (var r = new StreamReader(m.Open()))
            if (JsonNode.Parse(r.ReadToEnd())?["app"]?.GetValue<string>() != "Bloom") throw Invalid(Tr("Bloom 설정 파일이 아닙니다. Bloom에서 내보낸 파일을 선택하세요.", "Not a Bloom settings file. Select a file exported from Bloom."));

        // read and check everything before anything on disk changes
        var incoming = new Dictionary<string, string>();
        foreach (string f in Files)
        {
            if (zip.GetEntry(f) is not { } e) continue;
            if (e.Length > 8 * 1024 * 1024) throw Invalid(Tr("설정 파일이 너무 큽니다. 더 작은 Bloom 설정 파일을 선택하세요.", "The settings file is too large. Select a valid Bloom settings file."));
            using var r = new StreamReader(e.Open());
            string text = r.ReadToEnd();
            if (JsonNode.Parse(text) is not JsonObject) throw Invalid(Tr("설정 파일 형식이 잘못되었습니다. Bloom에서 내보낸 파일을 선택하세요.", "Invalid settings file format. Select a file exported from Bloom."));
            incoming[f] = text;
        }
        if (incoming.Count == 0) throw Invalid(Tr("설정이 없는 파일입니다. Bloom에서 내보낸 파일을 선택하세요.", "No settings found in this file. Select a file exported from Bloom."));
        if (incoming.TryGetValue("settings.json", out string? settings)) incoming["settings.json"] = KeepLocal(settings);

        // scheduled AI commands come in paused: a file from elsewhere must not make the AI run by itself
        int paused = 0;
        if (incoming.TryGetValue("usercommands.json", out string? commandsText))
        {
            var commands = (JsonObject)JsonNode.Parse(commandsText)!;
            paused = ImportCounts.PauseScheduled(commands);
            incoming["usercommands.json"] = commands.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        }
        JsonObject? Node(string f) => incoming.TryGetValue(f, out string? t) ? JsonNode.Parse(t) as JsonObject : null;
        counts = ImportCounts.Of(Node("usercommands.json"), Node("favorites.json"), Node("quicklinks.json"), paused);

        string backup = Paths.In(Path.Combine("backups", (backupTimestamp ?? DateTime.Now).ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(backup);
        foreach (string f in incoming.Keys)
            if (File.Exists(Paths.In(f))) File.Copy(Paths.In(f), Path.Combine(backup, f));
        foreach (var (f, text) in incoming)
        {
            string dest = Paths.In(f);
            AtomicFile.Write(dest, stream =>
            {
                using var writer = new StreamWriter(stream);
                writer.Write(text);
            });
        }
        return incoming.Keys.ToList();
    }

    /// The imported settings with this PC's own values (CLI paths, first-run state) left as they are here.
    private static string KeepLocal(string imported)
    {
        var node = (JsonObject)JsonNode.Parse(imported)!;
        JsonObject? here = File.Exists(Paths.In("settings.json")) ? JsonNode.Parse(File.ReadAllText(Paths.In("settings.json"))) as JsonObject : null;
        RemoveLocal(node);
        foreach (string key in Local)
        {
            string? mine = here?.Select(kv => kv.Key).FirstOrDefault(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase));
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
