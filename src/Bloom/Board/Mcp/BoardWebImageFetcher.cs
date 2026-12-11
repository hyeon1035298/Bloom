using System;
using System.Buffers.Binary;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace Bloom.Board.Mcp;

/// SSRF-guarded HTTPS fetcher for remote reference images placed by AI via board_add_items(imageUrl).
internal static class BoardWebImageFetcher
{
    public const long MaxWebImageBytes = 20L * 1024 * 1024;
    public const int MaxImageDimension = 16384;
    public const long MaxImagePixels = 64_000_000L;
    private const int MaxSourceUrlLength = 2048;
    private const int MaxRedirects = 3;
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(15);

    /// Accepts only clean https:// URLs on default port 443 with no userinfo or private/local host literals.
    public static Uri ValidateImageUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || url.Length > MaxSourceUrlLength || HasControlOrEdgeWhitespace(url))
            throw new BoardMcpException("imageUrl must be a valid https URL.");
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new BoardMcpException("imageUrl must use https.");
        if (!string.IsNullOrEmpty(uri.UserInfo) || !uri.IsDefaultPort)
            throw new BoardMcpException("imageUrl cannot include credentials or a custom port.");

        string host = uri.DnsSafeHost.TrimEnd('.');
        if (IsDisallowedHost(host))
            throw new BoardMcpException("imageUrl host is not allowed.");
        if (IPAddress.TryParse(host, out var ip) && !IsPublicIp(ip))
            throw new BoardMcpException("imageUrl cannot point to a private or loopback IP.");

        return uri;
    }

    /// Validates an optional sourceUrl citation (http:// or https://, no userinfo or control chars).
    public static string ValidateSourceUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || url.Length > MaxSourceUrlLength || HasControlOrEdgeWhitespace(url))
            throw new BoardMcpException("sourceUrl must be a valid http or https URL.");
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            throw new BoardMcpException("sourceUrl must use http or https.");
        if (!string.IsNullOrEmpty(uri.UserInfo) || string.IsNullOrEmpty(uri.Host))
            throw new BoardMcpException("sourceUrl cannot include credentials.");
        return url;
    }

    /// True only when `address` is a publicly routable unicast address; IPv6 allows only Global Unicast 2000::/3
    /// excluding Teredo, benchmarking, Orchid, documentation, and non-public 6to4/NAT64 targets.
    public static bool IsPublicIp(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            Span<byte> b = stackalloc byte[4];
            if (!address.TryWriteBytes(b, out _)) return false;
            return !IsNonPublicV4(b);
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.IPv6None) || address.IsIPv6LinkLocal || address.IsIPv6SiteLocal)
                return false;
            Span<byte> b = stackalloc byte[16];
            if (!address.TryWriteBytes(b, out _)) return false;
            if (b[0] == 0x00 && b[1] == 0x64 && b[2] == 0xFF && b[3] == 0x9B &&
                b[4] == 0 && b[5] == 0 && b[6] == 0 && b[7] == 0 &&
                b[8] == 0 && b[9] == 0 && b[10] == 0 && b[11] == 0)
                return !IsNonPublicV4(b.Slice(12, 4)); // 64:ff9b::/96 NAT64
            if ((b[0] & 0xE0) != 0x20) return false; // only IANA Global Unicast 2000::/3
            if (b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x00 && b[3] == 0x00) return false; // 2001:0000::/32 Teredo
            if (b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x00 && b[3] == 0x02 && b[4] == 0x00 && b[5] == 0x00) return false; // 2001:2::/48
            if (b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x00 && ((b[3] & 0xF0) is 0x10 or 0x20)) return false; // Orchid v1/v2
            if (b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x0D && b[3] == 0xB8) return false; // 2001:db8::/32
            if (b[0] == 0x20 && b[1] == 0x02) return !IsNonPublicV4(b.Slice(2, 4)); // 2002::/16 6to4
            return true;
        }

        return false;
    }

    /// Sniffs safe raster image magic bytes; returns null for HTML, scripts, SVG, or unknown binary formats.
    public static string? SniffImageExtension(ReadOnlySpan<byte> header)
    {
        if (header.Length >= 8 &&
            header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47 &&
            header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A)
            return ".png";

        if (header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
            return ".jpg";

        if (header.Length >= 6 &&
            header[0] == (byte)'G' && header[1] == (byte)'I' && header[2] == (byte)'F' && header[3] == (byte)'8' &&
            (header[4] == (byte)'7' || header[4] == (byte)'9') && header[5] == (byte)'a')
            return ".gif";

        if (header.Length >= 12 &&
            header[0] == (byte)'R' && header[1] == (byte)'I' && header[2] == (byte)'F' && header[3] == (byte)'F' &&
            header[8] == (byte)'W' && header[9] == (byte)'E' && header[10] == (byte)'B' && header[11] == (byte)'P')
            return ".webp";

        return null;
    }

    /// Reads PNG/GIF/WebP/JPEG header dimensions without allocating pixel buffers; false when malformed or past safe caps.
    public static bool TryReadSafeDimensions(ReadOnlySpan<byte> data, string ext, out int width, out int height)
    {
        width = 0;
        height = 0;
        bool parsed = ext switch
        {
            ".png" => TryPngDimensions(data, out width, out height),
            ".gif" => TryGifDimensions(data, out width, out height),
            ".webp" => TryWebpDimensions(data, out width, out height),
            ".jpg" => TryJpegDimensions(data, out width, out height),
            _ => false,
        };
        if (!parsed) return false;
        return width > 0 && height > 0 && width <= MaxImageDimension && height <= MaxImageDimension && (long)width * height <= MaxImagePixels;
    }

    /// Downloads `url` using DNS-rebinding protection, bounded redirects, size & pixel limits, and magic-byte sniffing.
    public static async Task<(byte[] Bytes, string Extension)> DownloadAsync(string url, CancellationToken ct)
    {
        Uri current = ValidateImageUrl(url);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(RequestTimeout);

        using var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            UseCookies = false,
            ConnectCallback = ConnectPublicAsync,
        };
        using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };

        for (int redirects = 0; ; redirects++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, current);
            HttpResponseMessage response;
            try
            {
                response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
            }
            catch (HttpRequestException ex) when (ex.InnerException is BoardMcpException mcp)
            {
                throw mcp;
            }
            using (response)
            {
                int status = (int)response.StatusCode;
                if (status is 301 or 302 or 303 or 307 or 308)
                {
                    if (redirects >= MaxRedirects || response.Headers.Location is not { } location)
                        throw new BoardMcpException("Too many or missing redirects when fetching imageUrl.");
                    var next = location.IsAbsoluteUri ? location : new Uri(current, location);
                    current = ValidateImageUrl(next.AbsoluteUri);
                    continue;
                }

                if (!response.IsSuccessStatusCode)
                    throw new BoardMcpException($"Could not download imageUrl (HTTP {status}).");

                if (response.Content.Headers.ContentLength > MaxWebImageBytes)
                    throw new BoardMcpException("The image at imageUrl exceeds 20 MB.");

                await using var stream = await response.Content.ReadAsStreamAsync(cts.Token).ConfigureAwait(false);
                byte[] bytes = await ReadBoundedAsync(stream, cts.Token).ConfigureAwait(false);
                string ext = SniffImageExtension(bytes) ?? throw new BoardMcpException("imageUrl did not return a PNG, JPEG, GIF or WebP image.");
                if (!TryReadSafeDimensions(bytes, ext, out _, out _))
                    throw new BoardMcpException("The image dimensions at imageUrl exceed allowed limits or are invalid.");
                return (bytes, ext);
            }
        }
    }

    private static bool TryPngDimensions(ReadOnlySpan<byte> d, out int w, out int h)
    {
        w = h = 0;
        if (d.Length < 24 || d[12] != 'I' || d[13] != 'H' || d[14] != 'D' || d[15] != 'R') return false;
        w = BinaryPrimitives.ReadInt32BigEndian(d.Slice(16, 4));
        h = BinaryPrimitives.ReadInt32BigEndian(d.Slice(20, 4));
        return true;
    }

    private static bool TryGifDimensions(ReadOnlySpan<byte> d, out int w, out int h)
    {
        w = h = 0;
        if (d.Length < 10) return false;
        w = BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(6, 2));
        h = BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(8, 2));
        return true;
    }

    private static bool TryWebpDimensions(ReadOnlySpan<byte> d, out int w, out int h)
    {
        w = h = 0;
        if (d.Length < 25) return false;
        if (d[12] == 'V' && d[13] == 'P' && d[14] == '8' && d[15] == 'L')
        {
            if (d[20] != 0x2F) return false;
            uint packed = BinaryPrimitives.ReadUInt32LittleEndian(d.Slice(21, 4));
            w = (int)(packed & 0x3FFF) + 1;
            h = (int)((packed >> 14) & 0x3FFF) + 1;
            return true;
        }
        if (d.Length < 30) return false;
        if (d[12] == 'V' && d[13] == 'P' && d[14] == '8' && d[15] == ' ')
        {
            if (d[23] != 0x9D || d[24] != 0x01 || d[25] != 0x2A) return false;
            w = BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(26, 2)) & 0x3FFF;
            h = BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(28, 2)) & 0x3FFF;
            return true;
        }
        if (d[12] == 'V' && d[13] == 'P' && d[14] == '8' && d[15] == 'X')
        {
            w = (d[24] | (d[25] << 8) | (d[26] << 16)) + 1;
            h = (d[27] | (d[28] << 8) | (d[29] << 16)) + 1;
            return true;
        }
        return false;
    }

    private static bool TryJpegDimensions(ReadOnlySpan<byte> d, out int w, out int h)
    {
        w = h = 0;
        int pos = 2;
        while (pos + 4 <= d.Length)
        {
            if (d[pos] != 0xFF) return false;
            while (pos < d.Length && d[pos] == 0xFF) pos++;
            if (pos >= d.Length) return false;
            byte marker = d[pos++];
            if (marker == 0x00 || (marker >= 0xD0 && marker <= 0xD9) || marker == 0x01)
            {
                if (marker == 0xD9 || marker == 0xDA) return false;
                continue;
            }
            if (pos + 2 > d.Length) return false;
            int segLen = BinaryPrimitives.ReadUInt16BigEndian(d.Slice(pos, 2));
            if (segLen < 2 || pos + segLen > d.Length) return false;
            bool isSof = marker is (>= 0xC0 and <= 0xC3) or (>= 0xC5 and <= 0xC7) or (>= 0xC9 and <= 0xCB) or (>= 0xCD and <= 0xCF);
            if (isSof)
            {
                if (segLen < 7) return false;
                h = BinaryPrimitives.ReadUInt16BigEndian(d.Slice(pos + 3, 2));
                w = BinaryPrimitives.ReadUInt16BigEndian(d.Slice(pos + 5, 2));
                return true;
            }
            if (marker == 0xDA) return false;
            pos += segLen;
        }
        return false;
    }

    private static async ValueTask<Stream> ConnectPublicAsync(SocketsHttpConnectionContext context, CancellationToken ct)
    {
        var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, ct).ConfigureAwait(false);
        if (addresses.Length == 0) throw new BoardMcpException("Could not resolve imageUrl host.");
        foreach (var address in addresses)
            if (!IsPublicIp(address)) throw new BoardMcpException("imageUrl resolved to a non-public IP address.");

        SocketException? last = null;
        foreach (var address in addresses)
        {
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(new IPEndPoint(address, context.DnsEndPoint.Port), ct).ConfigureAwait(false);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (SocketException ex)
            {
                socket.Dispose();
                last = ex;
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }
        throw last is not null ? last : new BoardMcpException("Could not connect to imageUrl host.");
    }

    private static async Task<byte[]> ReadBoundedAsync(Stream stream, CancellationToken ct)
    {
        using var ms = new MemoryStream();
        byte[] buffer = new byte[81920];
        long total = 0;
        while (true)
        {
            int read = await stream.ReadAsync(buffer, ct).ConfigureAwait(false);
            if (read == 0) break;
            total += read;
            if (total > MaxWebImageBytes)
                throw new BoardMcpException("The image at imageUrl exceeds 20 MB.");
            ms.Write(buffer, 0, read);
        }
        return ms.ToArray();
    }

    private static bool IsNonPublicV4(ReadOnlySpan<byte> b) =>
        b[0] == 0 || // 0.0.0.0/8
        b[0] == 10 || // 10.0.0.0/8
        (b[0] == 100 && (b[1] & 0xC0) == 64) || // 100.64.0.0/10 CGNAT
        b[0] == 127 || // 127.0.0.0/8
        (b[0] == 169 && b[1] == 254) || // 169.254.0.0/16 link-local / metadata
        (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || // 172.16.0.0/12
        (b[0] == 192 && b[1] == 0 && b[2] == 0) || // 192.0.0.0/24
        (b[0] == 192 && b[1] == 0 && b[2] == 2) || // 192.0.2.0/24 TEST-NET-1
        (b[0] == 192 && b[1] == 168) || // 192.168.0.0/16
        (b[0] == 198 && (b[1] == 18 || b[1] == 19)) || // 198.18.0.0/15
        (b[0] == 198 && b[1] == 51 && b[2] == 100) || // 198.51.100.0/24 TEST-NET-2
        (b[0] == 203 && b[1] == 0 && b[2] == 113) || // 203.0.113.0/24 TEST-NET-3
        b[0] >= 224; // 224.0.0.0/4 multicast + 240.0.0.0/4 reserved/broadcast

    private static bool IsDisallowedHost(string host) =>
        string.IsNullOrEmpty(host) ||
        host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
        host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase) ||
        host.EndsWith(".local", StringComparison.OrdinalIgnoreCase) ||
        host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase);

    private static bool HasControlOrEdgeWhitespace(string s)
    {
        if (s.Length == 0 || char.IsWhiteSpace(s[0]) || char.IsWhiteSpace(s[^1])) return true;
        foreach (char c in s)
            if (char.IsControl(c)) return true;
        return false;
    }
}
