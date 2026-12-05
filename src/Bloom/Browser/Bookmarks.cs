using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Browser;

/// 브라우저 북마크 (설정 > 기능): the bookmarks of the Chromium browsers on this PC (Chrome, Edge, Whale, Brave,
/// Vivaldi, Opera …, every profile) and of the folders added in 설정 > 런처 › 웹 검색 › 북마크 폴더, read from their
/// `Bookmarks` files, which the browsers keep as JSON. Read only, never written; read again on a worker when a file
/// changes, so a keystroke never waits for it (the search uses the list read last). Their icons come from the same
/// profile folders (BookmarkIcons), read right after.
internal static class Bookmarks
{
    /// Where each browser keeps its profiles (under %LOCALAPPDATA%, Opera under %APPDATA%).
    private static readonly (string name, string dir)[] KnownBrowsers =
    {
        ("Chrome", Local(@"Google\Chrome\User Data")),
        ("Edge", Local(@"Microsoft\Edge\User Data")),
        ("Whale", Local(@"Naver\Naver Whale\User Data")),
        ("Brave", Local(@"BraveSoftware\Brave-Browser\User Data")),
        ("Vivaldi", Local(@"Vivaldi\User Data")),
        ("Chromium", Local(@"Chromium\User Data")),
        ("Aside", Local(@"Aside\User Data")),
        ("Opera", Roaming(@"Opera Software\Opera Stable")),
        ("Opera GX", Roaming(@"Opera Software\Opera GX Stable")),
    };

    private const string FileName = "Bookmarks";

    /// The files are looked at again at most this often (each look is one stat per file).
    private static readonly TimeSpan Recheck = TimeSpan.FromSeconds(30);

    /// Which files there are (each browser's profiles, the user's folders) is found again at most this often; in between
    /// a look only asks the known files' times.
    private static readonly TimeSpan Rediscover = TimeSpan.FromMinutes(5);

    private static IReadOnlyList<Bookmark> all = Array.Empty<Bookmark>();
    private static string stamp = ""; // the files and their times the list was read from (the worker's)
    private static Found? found; // the files found last (the worker's; Forget drops it)

    /// The files found for a list of folders, and when (UTC).
    private sealed record Found(string Folders, DateTime At, List<(string path, string from)> Files);
    private static DateTime checkedAt = DateTime.MinValue; // the UI thread's
    private static int loading; // 1 while a worker reads

    private static string Local(string rel) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), rel);

    private static string Roaming(string rel) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), rel);

    /// Every bookmark, one per address (the first browser's name kept), as read last; at most every Recheck a worker
    /// looks whether a file changed and reads them again. Called on the UI thread.
    public static IReadOnlyList<Bookmark> All()
    {
        if (DateTime.UtcNow - checkedAt >= Recheck && Interlocked.CompareExchange(ref loading, 1, 0) == 0)
        {
            checkedAt = DateTime.UtcNow;
            var folders = Settings.Current.BookmarkFolders.ToArray(); // the settings are the UI thread's
            _ = Task.Run(() =>
            {
                try
                {
                    Load(folders);
                }
                catch (Exception e)
                {
                    Log.Error("bookmarks", e);
                }
                finally
                {
                    Volatile.Write(ref loading, 0);
                }
            });
        }
        return Volatile.Read(ref all);
    }

    /// Read again at the next look (a folder was added to or taken off 설정's list). UI thread.
    public static void Forget()
    {
        checkedAt = DateTime.MinValue;
        Volatile.Write(ref found, null);
        Volatile.Write(ref stamp, "");
    }

    private static void Load(string[] folders)
    {
        var files = Known(folders);
        string now = string.Join('|', files.Select(f => f.path + "@" + File.GetLastWriteTimeUtc(f.path).Ticks));
        if (now == Volatile.Read(ref stamp))
        {
            BookmarkIcons.ReadIfChanged(); // the bookmarks as they were: their icons may have come since
            return;
        }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var list = new List<Bookmark>();
        var profiles = new List<(string profile, List<string> urls)>(); // each file's folder holds its browser's Favicons
        foreach (var (path, from) in files)
        {
            var read = Read(path, from);
            profiles.Add((Path.GetDirectoryName(path) ?? "", read.Select(b => b.Url).ToList()));
            foreach (var b in read)
                if (seen.Add(b.Url)) list.Add(b);
        }
        Volatile.Write(ref all, list);
        Volatile.Write(ref stamp, now); // only once read: a failed read is tried again at the next look
        BookmarkIcons.Read(profiles); // after the list is out: the search has the bookmarks while their icons are read
    }

    /// The files found within Rediscover for the same folders, else found now.
    private static List<(string path, string from)> Known(string[] folders)
    {
        string key = string.Join('|', folders);
        if (Volatile.Read(ref found) is { } had && had.Folders == key && DateTime.UtcNow - had.At < Rediscover) return had.Files;
        var files = Files(folders);
        Volatile.Write(ref found, new Found(key, DateTime.UtcNow, files));
        return files;
    }

    /// The Bookmarks files found: each known browser's profiles, then the user's folders.
    private static List<(string path, string from)> Files(string[] folders)
    {
        var list = new List<(string path, string from)>();
        if (!Demo.On) // recording mode shows nothing of this PC: only the folders it was given
            foreach (var (name, dir) in KnownBrowsers) Expand(dir, name, list);
        foreach (string dir in folders)
            if (dir.Length > 0) Expand(dir, Path.GetFileName(Path.TrimEndingDirectorySeparator(dir)), list);
        return list.DistinctBy(f => f.path.ToLowerInvariant()).ToList();
    }

    /// A Bookmarks file itself, a profile folder holding one, or a browser's data folder whose profiles (Default,
    /// Profile 1 …) each hold one.
    internal static void Expand(string path, string from, List<(string path, string from)> into)
    {
        try
        {
            if (File.Exists(path))
            {
                into.Add((path, from));
                return;
            }
            if (!Directory.Exists(path)) return;
            string own = Path.Combine(path, FileName);
            if (File.Exists(own))
            {
                into.Add((own, from));
                return;
            }
            foreach (var profile in Directory.EnumerateDirectories(path).Order(StringComparer.OrdinalIgnoreCase))
            {
                string name = Path.GetFileName(profile);
                if (!name.Equals("Default", StringComparison.OrdinalIgnoreCase) && !name.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase)) continue;
                string file = Path.Combine(profile, FileName);
                if (File.Exists(file)) into.Add((file, from));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write("bookmarks: " + e.Message);
        }
    }

    private static List<Bookmark> Read(string path, string from)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); // the browser may be writing it
            using var doc = JsonDocument.Parse(fs);
            return Parse(doc.RootElement, from);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            Log.Write("bookmarks " + from + ": " + e.Message);
            return new List<Bookmark>();
        }
    }

    /// A Bookmarks file's "roots" (bookmark_bar, other, synced …), each a tree of folders and urls.
    internal static List<Bookmark> Parse(JsonElement root, string from)
    {
        var list = new List<Bookmark>();
        if (!root.TryGetProperty("roots", out var roots) || roots.ValueKind != JsonValueKind.Object) return list;
        foreach (var top in roots.EnumerateObject())
            if (top.Value.ValueKind == JsonValueKind.Object) Walk(top.Value, "", from, list, 0);
        return list;
    }

    private const int MaxDepth = 32;

    private static void Walk(JsonElement node, string folder, string from, List<Bookmark> list, int depth)
    {
        if (depth > MaxDepth || node.ValueKind != JsonValueKind.Object) return; // a file another program wrote may hold anything
        string name = node.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() ?? "" : "";
        string type = node.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() ?? "" : "";
        if (type == "url")
        {
            if (node.TryGetProperty("url", out var u) && u.ValueKind == JsonValueKind.String && u.GetString() is { } url && (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
                list.Add(new Bookmark(name.Length > 0 ? name : url, url, folder, from));
            return;
        }
        if (!node.TryGetProperty("children", out var children) || children.ValueKind != JsonValueKind.Array) return;
        string inside = depth == 0 ? "" : folder.Length == 0 ? name : folder + " › " + name; // the roots (bookmark bar, other) go unnamed
        foreach (var child in children.EnumerateArray()) Walk(child, inside, from, list, depth + 1);
    }
}
