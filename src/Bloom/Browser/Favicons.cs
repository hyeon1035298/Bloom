using System;
using System.Buffers;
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

/// Site icons for 사이트 바로 가기 rows: each site's own icon, asked of that site once and kept as a PNG under
/// Local\favicons. What is asked: the site's first page (following its redirects) for an icon link, then that icon,
/// which may sit on the site's own file server, else /favicon.ico; without cookies. Bookmarks show their browser's own
/// icon (BookmarkIcons), else one already kept here (Cached with fetch off): searching them never contacts their sites.
/// Addresses on this PC or the local network (localhost, 192.168.x.x, a name without a dot) are never asked;
/// 설정 > 런처 › 웹 검색 › 사이트 아이콘 받기 off asks nothing.
internal static partial class Favicons
{
    /// A kept icon is asked for again after this long; a site that answered with none, after the shorter wait.
    private static readonly TimeSpan Fresh = TimeSpan.FromDays(30), RetryMissing = TimeSpan.FromDays(7);

    /// A site that could not be reached (offline, still connecting after start, no DNS) is asked again after this long;
    /// remembered only while Bloom runs, so the next start tries at once.
    private static readonly TimeSpan RetryUnreachable = TimeSpan.FromMinutes(10);

    /// One request with its body, at most this long (a site that sends its headers and then stalls lets go).
    private static readonly TimeSpan RequestLimit = TimeSpan.FromSeconds(8);

    private const int MaxPage = 256 * 1024; // the icon links are in the page's head
    private const int MaxIcon = 512 * 1024;
    private const int Wanted = 64; // px: the largest kept (a row icon is 24 DIP, up to 48 px at 200 %)
    private const string Missing = ".none"; // beside where the PNG would be: this site answered and gave no icon

    private enum Outcome
    {
        Got,
        NoIcon, // the site answered; nothing it offered was a picture
        Unreachable, // no answer, or the icon could not be written: tried again later
    }

    private static readonly HttpClient Http = MakeClient();
    private static readonly SemaphoreSlim Gate = new(2); // two sites at a time
    private static readonly ConcurrentDictionary<string, bool> Fetching = new();
    private static readonly ConcurrentDictionary<string, (string? png, DateTime checkedAt)> Known = new();
    private static readonly ConcurrentDictionary<string, DateTime> RetryAfter = new();

    /// After an icon arrives (on a worker thread): the rows showing sites take it in place.
    public static event Action? Fetched;

    public static string Dir => Path.Combine(Paths.Local, "favicons");

    /// The kept icon of the URL's site, or null; with `fetch`, asks the site in the background when it has none yet or
    /// it is old.
    public static string? Cached(string url, bool fetch = true)
    {
        if (!Settings.Current.SiteIcons || Quicklinks.HostOf(url) is not { } host || FileName(host) is not { } name) return null;
        if (Known.TryGetValue(name, out var known) && DateTime.UtcNow - known.checkedAt < TimeSpan.FromMinutes(1)) return known.png;
        string png = Path.Combine(Dir, name + ".png");
        var have = new FileInfo(png);
        var none = new FileInfo(png + Missing);
        DateTime? last = have.Exists ? have.LastWriteTimeUtc : none.Exists ? none.LastWriteTimeUtc : null;
        if (fetch && (last is not { } at || DateTime.UtcNow - at > (have.Exists ? Fresh : RetryMissing))) Start(host, png);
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

    /// Never asked: localhost, a name without a dot (an intranet machine), *.local, and private, loopback or link-local
    /// addresses.
    internal static bool Local(string host)
    {
        if (host == "localhost" || host.EndsWith(".local", StringComparison.Ordinal) || !host.Contains('.')) return true;
        if (!System.Net.IPAddress.TryParse(host, out var ip)) return false;
        if (System.Net.IPAddress.IsLoopback(ip) || ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6UniqueLocal) return true;
        var b = ip.GetAddressBytes();
        return b.Length == 4 && (b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and < 32) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254));
    }

    private static void Start(string host, string png)
    {
        if (Local(host) || (RetryAfter.TryGetValue(host, out var after) && DateTime.UtcNow < after)) return;
        if (!Fetching.TryAdd(host, true)) return;
        _ = Task.Run(async () =>
        {
            await Gate.WaitAsync();
            var outcome = Outcome.Unreachable;
            try
            {
                outcome = await Fetch(host, png);
            }
            catch (Exception e) // anything unforeseen counts as unreachable: asked again later, not every minute
            {
                Log.Write("favicon " + host + ": " + e.GetType().Name + ": " + e.Message);
            }
            finally
            {
                if (outcome == Outcome.Unreachable) RetryAfter[host] = DateTime.UtcNow + RetryUnreachable;
                else RetryAfter.TryRemove(host, out _);
                Known.TryRemove(Path.GetFileNameWithoutExtension(png), out _);
                Gate.Release();
                Fetching.TryRemove(host, out _);
            }
            if (outcome == Outcome.Got) Fetched?.Invoke();
        });
    }

    private static async Task<Outcome> Fetch(string host, string png)
    {
        Directory.CreateDirectory(Dir);
        var site = new Uri("https://" + host + "/");
        var (answered, page, html) = await Page(site);
        bool anyFile = false;
        foreach (var icon in IconLinks(html, page).Append(new Uri(page, "/favicon.ico")).Distinct())
        {
            if (icon.Scheme != Uri.UriSchemeHttps && icon.Scheme != Uri.UriSchemeHttp) continue;
            if (await Bytes(icon) is not { } bytes) continue;
            anyFile = true;
            if (Decode(bytes) is not { } picture) continue;
            // written beside it, then put in its place: a row never reads a half-written file
            try
            {
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(picture));
                AtomicFile.Write(png, enc.Save);
                File.Delete(png + Missing);
                return Outcome.Got;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log.Write("favicon " + host + ": " + e.Message);
                return Outcome.Unreachable;
            }
        }
        if (!answered && !anyFile) return Outcome.Unreachable;
        File.WriteAllText(png + Missing, "");
        return Outcome.NoIcon;
    }

    /// The site's first page (where it ended up after redirects) and up to MaxPage of its text; `answered` false when
    /// the site gave no answer at all.
    private static async Task<(bool answered, Uri page, string html)> Page(Uri site)
    {
        using var limit = new CancellationTokenSource(RequestLimit);
        try
        {
            using var res = await Http.GetAsync(site, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            var at = res.RequestMessage?.RequestUri ?? site;
            if (!res.IsSuccessStatusCode || res.Content.Headers.ContentType?.MediaType?.Contains("html", StringComparison.OrdinalIgnoreCase) != true) return (true, at, "");
            await using var stream = await res.Content.ReadAsStreamAsync(limit.Token);
            byte[] buf = ArrayPool<byte>.Shared.Rent(MaxPage); // lent, not made for each site (it was a large object each time)
            try
            {
                int n = 0, read;
                while (n < MaxPage && (read = await stream.ReadAsync(buf.AsMemory(n, MaxPage - n), limit.Token)) > 0) n += read;
                return (true, at, System.Text.Encoding.UTF8.GetString(buf, 0, n));
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buf);
            }
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException)
        {
            return (false, site, "");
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

    /// The icon file, read whole (at most MaxIcon) within RequestLimit; null when it isn't there.
    private static async Task<byte[]?> Bytes(Uri icon)
    {
        using var limit = new CancellationTokenSource(RequestLimit);
        try
        {
            using var res = await Http.GetAsync(icon, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            if (!res.IsSuccessStatusCode || res.Content.Headers.ContentLength > MaxIcon) return null;
            await using var stream = await res.Content.ReadAsStreamAsync(limit.Token);
            const int most = MaxIcon + 1; // one more than kept: a longer icon is told by filling it
            byte[] buf = ArrayPool<byte>.Shared.Rent(most);
            try
            {
                int n = 0, read;
                while (n < most && (read = await stream.ReadAsync(buf.AsMemory(n, most - n), limit.Token)) > 0) n += read;
                return n is > 0 and <= MaxIcon ? buf[..n] : null;
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buf);
            }
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException)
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
        catch (Exception) // WIC refuses odd files in many ways (COMException among them): not a picture
        {
            return null;
        }
    }

    private static HttpClient MakeClient()
    {
        var http = new HttpClient(new HttpClientHandler { UseCookies = false, AutomaticDecompression = System.Net.DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Bloom");
        return http;
    }
}
