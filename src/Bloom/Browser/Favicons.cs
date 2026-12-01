using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Browser;

/// Site icons for 사이트 바로 가기 rows (and anything else that names a site): each site's own icon, asked of that site
/// once and kept as a PNG under Local\favicons. Only the site itself is asked (its page for an icon link, else
/// /favicon.ico), without cookies; 설정 > 검색 › 사이트 아이콘 받기 off asks nothing.
internal static partial class Favicons
{
    /// A kept icon is asked for again after this long; a site that gave none, after the shorter wait.
    private static readonly TimeSpan Fresh = TimeSpan.FromDays(30), RetryMissing = TimeSpan.FromDays(7);

    private const int MaxPage = 256 * 1024; // the icon links are in the page's head
    private const int MaxIcon = 512 * 1024;
    private const int Wanted = 64; // px: the largest kept (a row icon is 24 DIP, up to 48 px at 200 %)
    private const string Missing = ".none"; // beside where the PNG would be: this site gave no icon

    private static readonly HttpClient Http = MakeClient();
    private static readonly SemaphoreSlim Gate = new(2); // two sites at a time
    private static readonly ConcurrentDictionary<string, bool> Fetching = new();
    private static readonly ConcurrentDictionary<string, (string? png, DateTime checkedAt)> Known = new();

    /// After an icon arrives (on a worker thread): the lists showing sites are drawn again.
    public static event Action? Fetched;

    public static string Dir => Path.Combine(Paths.Local, "favicons");

    /// The kept icon of the URL's site, or null; asks the site in the background when it has none yet or it is old.
    public static string? Cached(string url)
    {
        if (!Settings.Current.SiteIcons || Quicklinks.HostOf(url) is not { } host || FileName(host) is not { } name) return null;
        if (Known.TryGetValue(name, out var known) && DateTime.UtcNow - known.checkedAt < TimeSpan.FromMinutes(1)) return known.png;
        string png = Path.Combine(Dir, name + ".png");
        var have = new FileInfo(png);
        var none = new FileInfo(png + Missing);
        DateTime? last = have.Exists ? have.LastWriteTimeUtc : none.Exists ? none.LastWriteTimeUtc : null;
        if (last is not { } at || DateTime.UtcNow - at > (have.Exists ? Fresh : RetryMissing)) Start(host, png);
        string? found = have.Exists ? png : null;
        Known[name] = (found, DateTime.UtcNow);
        return found;
    }

    /// The file name for a host: letters, digits, dots and dashes only (null for anything else).
    internal static string? FileName(string host)
    {
        host = host.ToLowerInvariant();
        return host.Length is > 0 and < 200 && host.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '.' or '-') ? host : null;
    }

    private static void Start(string host, string png)
    {
        if (!Fetching.TryAdd(host, true)) return;
        _ = Task.Run(async () =>
        {
            await Gate.WaitAsync();
            try
            {
                bool got = await Fetch(host, png);
                Known.TryRemove(Path.GetFileNameWithoutExtension(png), out _);
                if (got) Fetched?.Invoke();
            }
            catch (Exception e)
            {
                Log.Write("favicon " + host + ": " + e.GetType().Name + ": " + e.Message);
            }
            finally
            {
                Gate.Release();
                Fetching.TryRemove(host, out _);
            }
        });
    }

    private static async Task<bool> Fetch(string host, string png)
    {
        Directory.CreateDirectory(Dir);
        var site = new Uri("https://" + host + "/");
        var (page, html) = await Page(site);
        foreach (var icon in IconLinks(html, page).Append(new Uri(page, "/favicon.ico")).Distinct())
        {
            if (icon.Scheme != Uri.UriSchemeHttps && icon.Scheme != Uri.UriSchemeHttp) continue;
            if (await Bytes(icon) is not { } bytes || Decode(bytes) is not { } picture) continue;
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(picture));
            using (var fs = File.Create(png)) enc.Save(fs);
            File.Delete(png + Missing);
            return true;
        }
        File.WriteAllText(png + Missing, "");
        return false;
    }

    /// The site's first page (where it ended up after redirects) and up to MaxPage of its text; the address itself and
    /// nothing when it does not answer.
    private static async Task<(Uri page, string html)> Page(Uri site)
    {
        try
        {
            using var res = await Http.GetAsync(site, HttpCompletionOption.ResponseHeadersRead);
            var at = res.RequestMessage?.RequestUri ?? site;
            if (!res.IsSuccessStatusCode || res.Content.Headers.ContentType?.MediaType?.Contains("html", StringComparison.OrdinalIgnoreCase) != true) return (at, "");
            await using var stream = await res.Content.ReadAsStreamAsync();
            var buf = new byte[MaxPage];
            int n = 0, read;
            while (n < buf.Length && (read = await stream.ReadAsync(buf.AsMemory(n))) > 0) n += read;
            return (at, System.Text.Encoding.UTF8.GetString(buf, 0, n));
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException)
        {
            return (site, "");
        }
    }

    [GeneratedRegex(@"<link\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex LinkTag();

    [GeneratedRegex(@"\b(rel|href|sizes)\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))", RegexOptions.IgnoreCase)]
    private static partial Regex Attribute();

    /// The page's icon links, best first: "icon" / "shortcut icon" nearest 32 px (any size listed counts), then the
    /// apple-touch-icon. SVG ones are left out (WPF can't read them).
    internal static IEnumerable<Uri> IconLinks(string html, Uri page)
    {
        var found = new List<(Uri uri, int rank)>();
        foreach (Match tag in LinkTag().Matches(html))
        {
            string? rel = null, href = null, sizes = null;
            foreach (Match a in Attribute().Matches(tag.Value))
            {
                string v = a.Groups[2].Success ? a.Groups[2].Value : a.Groups[3].Success ? a.Groups[3].Value : a.Groups[4].Value;
                switch (a.Groups[1].Value.ToLowerInvariant())
                {
                    case "rel": rel = v.ToLowerInvariant(); break;
                    case "href": href = System.Net.WebUtility.HtmlDecode(v.Trim()); break;
                    case "sizes": sizes = v.ToLowerInvariant(); break;
                }
            }
            if (rel is null || href is not { Length: > 0 } || href.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)) continue;
            var words = rel.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            bool touch = words.Any(w => w.StartsWith("apple-touch-icon", StringComparison.Ordinal));
            if (!touch && !words.Contains("icon")) continue;
            if (!Uri.TryCreate(page, href, out var uri)) continue;
            found.Add((uri, (touch ? 1000 : 0) + SizeRank(sizes)));
        }
        return found.OrderBy(f => f.rank).Select(f => f.uri);
    }

    /// How far a link's listed size is from 32 px (no size listed: in between).
    private static int SizeRank(string? sizes)
    {
        if (sizes is null) return 40;
        int best = int.MaxValue;
        foreach (var s in sizes.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            if (s.Split('x') is [var w, _] && int.TryParse(w, System.Globalization.CultureInfo.InvariantCulture, out int px)) best = Math.Min(best, Math.Abs(px - 32));
        return best == int.MaxValue ? 40 : best;
    }

    private static async Task<byte[]?> Bytes(Uri icon)
    {
        try
        {
            using var res = await Http.GetAsync(icon, HttpCompletionOption.ResponseHeadersRead);
            if (!res.IsSuccessStatusCode || res.Content.Headers.ContentLength > MaxIcon) return null;
            var bytes = await res.Content.ReadAsByteArrayAsync();
            return bytes.Length is > 0 and <= MaxIcon ? bytes : null;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException)
        {
            return null;
        }
    }

    /// The picture's frame nearest Wanted px (an .ico has several), at most Wanted px; null when it isn't a picture.
    private static BitmapSource? Decode(byte[] bytes)
    {
        try
        {
            using var ms = new MemoryStream(bytes);
            var frames = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames;
            BitmapSource? best = frames.Where(f => f.PixelWidth >= 16).OrderBy(f => Math.Abs(f.PixelWidth - Wanted)).FirstOrDefault();
            if (best is null) return null;
            if (best.PixelWidth > Wanted)
                best = new TransformedBitmap(best, new ScaleTransform((double)Wanted / best.PixelWidth, (double)Wanted / best.PixelWidth));
            best.Freeze();
            return best;
        }
        catch (Exception e) when (e is NotSupportedException or FileFormatException or ArgumentException or InvalidOperationException or OverflowException)
        {
            return null;
        }
    }

    private static HttpClient MakeClient()
    {
        var http = new HttpClient(new HttpClientHandler { UseCookies = false, AutomaticDecompression = System.Net.DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(5) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Bloom");
        return http;
    }
}
