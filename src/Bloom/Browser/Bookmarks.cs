using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Browser;

/// 브라우저 북마크 (설정 > 기능): the bookmarks of the Chromium browsers on this PC (Chrome, Edge, Whale, Brave,
/// Vivaldi, Opera …, every profile) and of the folders added in 설정 > 검색 › 북마크 폴더, read from their
/// `Bookmarks` files, which the browsers keep as JSON. Read only, never written; read again when a file changes.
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
    private static readonly TimeSpan Recheck = TimeSpan.FromSeconds(5);

    private static readonly object Lock = new();
    private static List<Bookmark> all = new();
    private static string stamp = "";
    private static DateTime checkedAt = DateTime.MinValue;

    private static string Local(string rel) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), rel);

    private static string Roaming(string rel) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), rel);

    /// Every bookmark, one per address (the first browser's name kept), read again when a file changed.
    public static IReadOnlyList<Bookmark> All()
    {
        lock (Lock)
        {
            if (DateTime.UtcNow - checkedAt < Recheck) return all;
            checkedAt = DateTime.UtcNow;
            var files = Files();
            string now = string.Join('|', files.Select(f => f.path + "@" + File.GetLastWriteTimeUtc(f.path).Ticks));
            if (now == stamp) return all;
            stamp = now;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var list = new List<Bookmark>();
            foreach (var (path, from) in files)
                foreach (var b in Read(path, from))
                    if (seen.Add(b.Url)) list.Add(b);
            all = list;
            return all;
        }
    }

    /// Read again on the next look (a folder was added to or taken off 설정's list).
    public static void Forget()
    {
        lock (Lock)
        {
            checkedAt = DateTime.MinValue;
            stamp = "";
        }
    }

    /// The Bookmarks files found: each known browser's profiles, then the user's folders.
    private static List<(string path, string from)> Files()
    {
        var list = new List<(string path, string from)>();
        foreach (var (name, dir) in KnownBrowsers) Expand(dir, name, list);
        foreach (string dir in Settings.Current.BookmarkFolders)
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

    private static IEnumerable<Bookmark> Read(string path, string from)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); // the browser may be writing it
            using var doc = JsonDocument.Parse(fs);
            return Parse(doc.RootElement, from);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Write("bookmarks " + from + ": " + e.Message);
            return Array.Empty<Bookmark>();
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
        if (depth > MaxDepth) return;
        string name = node.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() ?? "" : "";
        string type = node.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() ?? "" : "";
        if (type == "url")
        {
            if (node.TryGetProperty("url", out var u) && u.GetString() is { } url && (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
                list.Add(new Bookmark(name.Length > 0 ? name : url, url, folder, from));
            return;
        }
        if (!node.TryGetProperty("children", out var children) || children.ValueKind != JsonValueKind.Array) return;
        string inside = depth == 0 ? "" : folder.Length == 0 ? name : folder + " › " + name; // the roots (bookmark bar, other) go unnamed
        foreach (var child in children.EnumerateArray()) Walk(child, inside, from, list, depth + 1);
    }
}
