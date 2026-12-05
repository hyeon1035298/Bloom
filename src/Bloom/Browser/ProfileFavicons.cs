using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bloom.Native;

namespace Bloom.Browser;

/// The site icons a Chromium browser keeps for the pages it has shown, read out of the `Favicons` database in a
/// profile folder (beside its Bookmarks file). Read only; nothing is asked of any site.
internal static class ProfileFavicons
{
    public const string FileName = "Favicons";

    /// A kept picture larger than this is left out (site icons are a few KB; a row never needs more).
    public const int MaxPng = 64 * 1024;

    private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    // icon_mapping(page_url, icon_id) → favicons(id, icon_type) → favicon_bitmaps(icon_id, width, image_data); a
    // picture over MaxPng is left out before one is picked, so a page with a large touch icon still gets its small one
    private static readonly string BitmapsOfPage = $"""
        SELECT b.id, b.width, f.icon_type FROM icon_mapping m
        JOIN favicons f ON f.id = m.icon_id
        JOIN favicon_bitmaps b ON b.icon_id = m.icon_id
        WHERE m.page_url = ?1 AND length(b.image_data) BETWEEN 1 AND {MaxPng}
        """;

    private const string BitmapData = "SELECT image_data FROM favicon_bitmaps WHERE id = ?1";

    /// Each given page address that has an icon, with what `keep` made of its PNG (called once per picture, so pages of
    /// the same site share one result and no PNG is held after it); null when the file can't be read. A browser that is
    /// running keeps its database locked: then it is read as it is on the disk, without a lock (an icon the browser is
    /// writing that moment may be missing until the next read), and `locked` says so.
    public static Dictionary<string, T>? Read<T>(string file, IReadOnlyCollection<string> urls, int px, Func<byte[], T> keep, out bool locked)
    {
        locked = false;
        if (!File.Exists(file)) return null;
        Dictionary<string, T>? found = null;
        try
        {
            if (SystemSqlite.ReadOnly(file, db => found = Read(db, urls, px, keep), busyMs: 0)) return found; // a lock is not waited out: a running browser keeps it
        }
        catch (InvalidDataException e) // held by its browser, else damaged or not a database: the read below tells
        {
            locked = SystemSqlite.InUse(e);
        }
        try
        {
            return SystemSqlite.ReadOnly(file, db => found = Read(db, urls, px, keep), immutable: true) ? found : null;
        }
        catch (InvalidDataException e) // not a Favicons database, or caught half written
        {
            Bloom.Core.Log.Write("bookmark icons: " + e.Message);
            return null;
        }
    }

    private static Dictionary<string, T> Read<T>(IntPtr db, IReadOnlyCollection<string> urls, int px, Func<byte[], T> keep)
    {
        var asked = urls.SelectMany(Variants).Distinct(StringComparer.Ordinal).ToList();
        var bitmaps = new Dictionary<string, List<FaviconBitmap>>(StringComparer.Ordinal);
        SystemSqlite.Each(db, BitmapsOfPage, asked, (page, row) =>
        {
            if (!bitmaps.TryGetValue(page, out var list)) bitmaps[page] = list = new List<FaviconBitmap>();
            list.Add(new FaviconBitmap(SystemSqlite.Int64(row, 0), (int)SystemSqlite.Int64(row, 1), (int)SystemSqlite.Int64(row, 2)));
        });

        var picked = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (string url in urls)
            if (Variants(url).Select(v => bitmaps.GetValueOrDefault(v)).FirstOrDefault(l => l is not null) is { } list && FaviconBitmap.Pick(list, px) is { } best)
                picked[url] = best.Id;

        var data = new Dictionary<long, T>();
        SystemSqlite.Each(db, BitmapData, picked.Values.Distinct(), (id, row) =>
        {
            if (SystemSqlite.Blob(row, 0, MaxPng) is { } png && IsPng(png)) data[id] = keep(png);
        });
        var result = new Dictionary<string, T>(StringComparer.Ordinal);
        foreach (var (url, id) in picked)
            if (data.TryGetValue(id, out var png)) result[url] = png;
        return result;
    }

    /// The addresses a bookmark's page may be kept under: its own first, then the same with or without a slash at the
    /// end (never with a query or a fragment changed).
    internal static IEnumerable<string> Variants(string url)
    {
        yield return url;
        if (url.Contains('?') || url.Contains('#')) yield break;
        yield return url.EndsWith('/') ? url[..^1] : url + "/";
    }

    internal static bool IsPng(byte[] bytes) => bytes.AsSpan().StartsWith(PngSignature);
}
