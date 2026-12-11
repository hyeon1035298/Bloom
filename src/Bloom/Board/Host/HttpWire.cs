using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Bloom.Board.Host;

/// One parsed HTTP/1.1 request head.
internal sealed record HttpRequestHead(string Method, string Path, string Query, IReadOnlyDictionary<string, string> Headers)
{
    public string? Header(string name) => Headers.TryGetValue(name, out var v) ? v : null;

    public string? QueryValue(string name) => ShareLink.QueryValue(Query, name);
}

/// The few pieces of HTTP/1.1 `--board-host` speaks, strict on purpose: a head of at most a fixed size in printable
/// ASCII with CRLF line ends (no bare CR or LF, no folded lines, no duplicate Content-Length or Host), a body by
/// Content-Length or chunked (never both), and one response per connection.
internal sealed class HttpWire
{
    public const int MaxHeaders = 64;
    public const int MaxTrailers = 16;
    public const int MaxTrailerBytes = 4096;
    private const int ReadChunkBytes = 64 * 1024;

    private readonly Stream stream;
    private readonly byte[] buffer = new byte[8192];
    private int pos;
    private int len;

    public HttpWire(Stream stream) => this.stream = stream;

    /// Bytes read from the connection past what was parsed.
    public int Buffered => len - pos;

    /// The request head; (null, 0) when the connection closed before a request, (null, status) for one refused.
    public async Task<(HttpRequestHead? Head, int Status)> ReadHeadAsync(int maxBytes, CancellationToken ct)
    {
        int budget = maxBytes;
        var (start, status) = await ReadLineAsync(budget, ct).ConfigureAwait(false);
        if (start is null) return (null, status);
        budget -= start.Length + 2;
        string[] parts = start.Split(' ');
        if (parts.Length != 3 || parts[0].Length is 0 or > 16 || !IsToken(parts[0]) || parts[1].Length == 0 || parts[1][0] != '/'
            || parts[2] is not ("HTTP/1.1" or "HTTP/1.0"))
            return (null, 400);
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        while (true)
        {
            if (budget <= 0) return (null, 431);
            var (line, lineStatus) = await ReadLineAsync(budget, ct).ConfigureAwait(false);
            if (line is null) return (null, lineStatus == 0 ? 400 : lineStatus);
            budget -= line.Length + 2;
            if (line.Length == 0) break;
            if (line[0] is ' ' or '\t') return (null, 400); // obsolete line folding
            int colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0 || !IsToken(line[..colon])) return (null, 400);
            string name = line[..colon];
            string value = line[(colon + 1)..].Trim(' ', '\t');
            if (headers.Count >= MaxHeaders) return (null, 431);
            if (headers.TryGetValue(name, out var before))
            {
                if (name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase) || name.Equals("Host", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase))
                    return (null, 400);
                headers[name] = before + ", " + value;
            }
            else headers[name] = value;
        }
        string target = parts[1];
        int q = target.IndexOf('?', StringComparison.Ordinal);
        return (new HttpRequestHead(parts[0], q < 0 ? target : target[..q], q < 0 ? "" : target[(q + 1)..], headers), 0);
    }

    /// The body (at most `maxBytes`): (body, 0), or (null, status) for one refused (411, 413, 400, 501).
    public async Task<(byte[]? Body, int Status)> ReadBodyAsync(HttpRequestHead head, int maxBytes, CancellationToken ct)
    {
        string? te = head.Header("Transfer-Encoding");
        string? cl = head.Header("Content-Length");
        if (te is not null)
        {
            if (cl is not null) return (null, 400); // both: the classic request-smuggling shape
            if (!te.Equals("chunked", StringComparison.OrdinalIgnoreCase)) return (null, 501);
            return await ReadChunkedAsync(maxBytes, ct).ConfigureAwait(false);
        }
        if (cl is null) return (null, 411);
        if (cl.Length is 0 or > 12 || !IsDigits(cl) || !long.TryParse(cl, out long length)) return (null, 400);
        if (length > maxBytes) return (null, 413);
        return await ReadBoundedLengthAsync((int)length, ct).ConfigureAwait(false);
    }

    private async Task<(byte[]? Body, int Status)> ReadChunkedAsync(int maxBytes, CancellationToken ct)
    {
        using var body = new MemoryStream();
        while (true)
        {
            var (sizeLine, status) = await ReadLineAsync(256, ct).ConfigureAwait(false);
            if (sizeLine is null) return (null, status == 0 ? 400 : status);
            int semi = sizeLine.IndexOf(';', StringComparison.Ordinal);
            string hex = (semi < 0 ? sizeLine : sizeLine[..semi]).Trim();
            if (hex.Length is 0 or > 8 || !int.TryParse(hex, System.Globalization.NumberStyles.AllowHexSpecifier, null, out int size) || size < 0)
                return (null, 400);
            if (size == 0) break;
            if (body.Length + size > maxBytes) return (null, 413);
            if (!await CopyExactAsync(body, size, ct).ConfigureAwait(false)) return (null, 400);
            var (end, _) = await ReadLineAsync(2, ct).ConfigureAwait(false);
            if (end is not { Length: 0 }) return (null, 400);
        }
        // trailers, up to the blank line, within MaxTrailers / MaxTrailerBytes
        int trailerBytes = 0;
        for (int i = 0; ; i++)
        {
            if (i >= MaxTrailers) return (null, 431);
            int remaining = MaxTrailerBytes - trailerBytes;
            if (remaining <= 0) return (null, 431);
            var (trailer, status) = await ReadLineAsync(Math.Min(1024, remaining), ct).ConfigureAwait(false);
            if (trailer is null) return (null, status == 0 ? 400 : status);
            if (trailer.Length == 0) break;
            trailerBytes += trailer.Length + 2;
        }
        return (body.ToArray(), 0);
    }

    private async Task<(byte[]? Body, int Status)> ReadBoundedLengthAsync(int length, CancellationToken ct)
    {
        if (length == 0) return ([], 0);
        using var body = new MemoryStream(Math.Min(length, ReadChunkBytes));
        return await CopyExactAsync(body, length, ct).ConfigureAwait(false) ? (body.ToArray(), 0) : (null, 400);
    }

    private async Task<bool> CopyExactAsync(Stream destination, int length, CancellationToken ct)
    {
        int buffered = Math.Min(Buffered, length);
        if (buffered > 0)
        {
            destination.Write(buffer, pos, buffered);
            pos += buffered;
        }
        int remaining = length - buffered;
        if (remaining <= 0) return true;
        var scratch = new byte[Math.Min(remaining, ReadChunkBytes)];
        while (remaining > 0)
        {
            int n = await stream.ReadAsync(scratch.AsMemory(0, Math.Min(remaining, scratch.Length)), ct).ConfigureAwait(false);
            if (n <= 0) return false;
            destination.Write(scratch, 0, n);
            remaining -= n;
        }
        return true;
    }

    /// One line without its CRLF, of at most `max` bytes of printable ASCII (and tabs); (null, 0) at the connection's
    /// end before any byte, (null, 400) for a bare CR or LF or another control byte, (null, 431) when too long.
    private async Task<(string? Line, int Status)> ReadLineAsync(int max, CancellationToken ct)
    {
        var line = new StringBuilder();
        bool any = false;
        bool cr = false;
        while (true)
        {
            if (pos >= len)
            {
                pos = 0;
                len = await stream.ReadAsync(buffer.AsMemory(), ct).ConfigureAwait(false);
                if (len <= 0)
                {
                    len = 0;
                    return (null, any ? 400 : 0);
                }
            }
            byte b = buffer[pos++];
            any = true;
            if (cr)
            {
                if (b != (byte)'\n') return (null, 400);
                return (line.ToString(), 0);
            }
            if (b == (byte)'\r')
            {
                cr = true;
                continue;
            }
            if (b == (byte)'\n' || (b < 0x20 && b != (byte)'\t') || b >= 0x7F) return (null, 400);
            if (line.Length >= max) return (null, 431);
            line.Append((char)b);
        }
    }

    /// Writes a whole response and flushes it. Every response says Connection: close and carries the same safety headers.
    public static async Task WriteResponseAsync(Stream stream, int status, string? contentType, ReadOnlyMemory<byte> body, string? extraHeaders, CancellationToken ct)
    {
        var head = new StringBuilder();
        head.Append("HTTP/1.1 ").Append(status).Append(' ').Append(Reason(status)).Append("\r\n");
        if (contentType is not null) head.Append("Content-Type: ").Append(contentType).Append("\r\n");
        if (status != 204) head.Append("Content-Length: ").Append(body.Length).Append("\r\n"); // a 204 has no body
        head.Append("Cache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\nX-Frame-Options: DENY\r\nConnection: close\r\n");
        if (extraHeaders is not null) head.Append(extraHeaders);
        head.Append("\r\n");
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head.ToString()), ct).ConfigureAwait(false);
        if (body.Length > 0) await stream.WriteAsync(body, ct).ConfigureAwait(false);
        await stream.FlushAsync(ct).ConfigureAwait(false);
    }

    /// A plain-text error response with no body worth reading.
    public static Task WriteStatusAsync(Stream stream, int status, string? extraHeaders, CancellationToken ct) =>
        WriteResponseAsync(stream, status, "text/plain; charset=utf-8", Encoding.ASCII.GetBytes(Reason(status)), extraHeaders, ct);

    public static string Reason(int status) => status switch
    {
        100 => "Continue",
        101 => "Switching Protocols",
        200 => "OK",
        204 => "No Content",
        400 => "Bad Request",
        403 => "Forbidden",
        404 => "Not Found",
        405 => "Method Not Allowed",
        409 => "Conflict",
        411 => "Length Required",
        413 => "Content Too Large",
        426 => "Upgrade Required",
        431 => "Request Header Fields Too Large",
        500 => "Internal Server Error",
        501 => "Not Implemented",
        503 => "Service Unavailable",
        _ => "Status",
    };

    private static bool IsDigits(string s)
    {
        foreach (char c in s)
            if (!char.IsAsciiDigit(c)) return false;
        return true;
    }

    /// An RFC 9110 token (method and header names).
    private static bool IsToken(string s)
    {
        foreach (char c in s)
            if (!(char.IsAsciiLetterOrDigit(c) || "!#$%&'*+-.^_`|~".Contains(c, StringComparison.Ordinal))) return false;
        return s.Length > 0;
    }
}
