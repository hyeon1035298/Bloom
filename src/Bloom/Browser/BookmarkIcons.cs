using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using Bloom.Core;

namespace Bloom.Browser;

/// The icons of 브라우저 북마크 rows: each bookmark's site icon as its own browser keeps it (the Favicons database in the
/// profile folder its Bookmarks file is in), read on the bookmarks' worker each time the bookmarks are read again, never
/// asked of a site, and again when a browser has stored icons since (ReadIfChanged). Kept as PNG files under
/// Local\bookmark-icons named by their content (pages of one site share a file); a file no bookmark uses any more goes
/// at the next read. Not under 사이트 아이콘 받기: nothing is downloaded.
internal static class BookmarkIcons
{
    /// px: the picture chosen for a row of 24 DIP, sharp up to 200 %.
    private const int Wanted = 48;

    /// Bookmarks looked up per read at most (memory: one address and one path each).
    private const int MaxLookups = 20_000;

    /// The Favicons files' times are looked at again at most this often: a browser in use stores icons every few
    /// seconds, and a bookmark's icon may come later than the bookmark (a page first visited after it was bookmarked,
    /// synced bookmarks, the browser just started).
    private static readonly TimeSpan Relook = TimeSpan.FromMinutes(2);

    private static Dictionary<string, string> byUrl = new(StringComparer.Ordinal); // address → PNG; replaced whole

    // the last read's profiles, their Favicons files' times then, and when they were last looked at (the worker's)
    private static IReadOnlyList<(string profile, List<string> urls)> lastProfiles = Array.Empty<(string, List<string>)>();
    private static string lastStamp = "";
    private static DateTime lookedAt = DateTime.MinValue;

    /// After a read that changed which rows have which icon (on the worker): the rows on screen take theirs in place.
    public static event Action? Changed;

    public static string Dir => Path.Combine(Paths.Local, "bookmark-icons");

    /// The PNG a bookmark row shows: its browser's own icon for the page, else the site's icon kept for 사이트 바로 가기
    /// (never asked of the site for a bookmark), else null.
    public static string? For(string url) => Volatile.Read(ref byUrl).GetValueOrDefault(url) ?? Favicons.Cached(url, fetch: false);

    /// QA and tests: the rows show no browser icon until the next read (which then counts as a change).
    internal static void ForgetForQa()
    {
        Volatile.Write(ref byUrl, new Dictionary<string, string>(StringComparer.Ordinal));
        lastProfiles = Array.Empty<(string, List<string>)>();
        lastStamp = "";
    }

    /// Reads the icons of each profile's bookmarks (profile folder → its bookmarks' addresses), the first profile that
    /// has one for an address giving it. On the bookmarks' worker, one read at a time.
    public static void Read(IReadOnlyList<(string profile, List<string> urls)> profiles)
    {
        var watch = Stopwatch.StartNew();
        lastProfiles = profiles;
        lastStamp = Stamp(profiles); // before the read: an icon stored while it runs is read at the next look
        lookedAt = DateTime.UtcNow;
        var old = Volatile.Read(ref byUrl);
        var next = new Dictionary<string, string>(StringComparer.Ordinal);
        int asked = 0, inUse = 0, unreadable = 0;
        foreach (var (profile, all) in profiles)
        {
            var urls = all.Where(u => !next.ContainsKey(u)).Distinct(StringComparer.Ordinal).Take(MaxLookups - asked).ToList();
            if (urls.Count == 0) continue;
            asked += urls.Count;
            var got = ProfileFavicons.Read(Path.Combine(profile, ProfileFavicons.FileName), urls, Wanted, Keep, out bool locked); // written as read: no PNG is held
            if (locked) inUse++;
            if (got is null)
            {
                if (File.Exists(Path.Combine(profile, ProfileFavicons.FileName))) unreadable++;
                foreach (string u in urls) // unreadable this time: what was read before stays
                    if (old.TryGetValue(u, out var had) && File.Exists(had)) next[u] = had;
                continue;
            }
            foreach (var (url, file) in got)
                if (file.Length > 0) next[url] = file;
        }
        Log.Write($"bookmark icons: {next.Count} of {asked} in {watch.ElapsedMilliseconds} ms ({profiles.Count} profiles, {inUse} in use, {unreadable} unreadable)");
        if (!Same(old, next))
        {
            Volatile.Write(ref byUrl, next);
            Changed?.Invoke();
        }
        Sweep(next.Values.ToHashSet(StringComparer.OrdinalIgnoreCase)); // once the rows have the new files: none is shown gone
    }

    /// The bookmarks unchanged: reads the icons again when a profile's Favicons file changed since the last read, its
    /// time looked at most every Relook. On the bookmarks' worker.
    public static void ReadIfChanged() => ReadIfChanged(Relook);

    internal static void ReadIfChanged(TimeSpan every)
    {
        if (lastProfiles.Count == 0 || DateTime.UtcNow - lookedAt < every) return;
        lookedAt = DateTime.UtcNow;
        if (Stamp(lastProfiles) != lastStamp) Read(lastProfiles);
    }

    /// The Favicons files' times (one stat each).
    private static string Stamp(IEnumerable<(string profile, List<string> urls)> profiles) =>
        string.Join('|', profiles.Select(p => File.GetLastWriteTimeUtc(Path.Combine(p.profile, ProfileFavicons.FileName)).Ticks));

    /// The file for a PNG: named by its content, written once ("" when it can't be written).
    private static string Keep(byte[] png)
    {
        string file = Path.Combine(Dir, Convert.ToHexStringLower(SHA256.HashData(png), 0, 16) + ".png");
        try
        {
            if (!File.Exists(file))
            {
                Directory.CreateDirectory(Dir);
                AtomicFile.WriteBytes(file, png, durable: false); // a cache: read again if a power cut loses it
            }
            return file;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write("bookmark icons: " + e.Message);
            return "";
        }
    }

    /// The kept PNGs no bookmark uses any more go (one a row is showing that moment goes at the next read).
    private static void Sweep(HashSet<string> used)
    {
        try
        {
            if (!Directory.Exists(Dir)) return;
            foreach (string file in Directory.EnumerateFiles(Dir, "*.png"))
            {
                if (used.Contains(file)) continue;
                try
                {
                    File.Delete(file);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) // one file: the rest still go
                {
                    Log.Write("bookmark icons: " + e.Message);
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) // the folder: tried again at the next read
        {
            Log.Write("bookmark icons: " + e.Message);
        }
    }

    private static bool Same(Dictionary<string, string> a, Dictionary<string, string> b) =>
        a.Count == b.Count && a.All(p => b.TryGetValue(p.Key, out var v) && v == p.Value);
}
