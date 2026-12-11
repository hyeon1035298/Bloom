using System;
using System.Diagnostics.CodeAnalysis;

namespace Bloom.Board.Host;

/// A board invitation: `https://<host>/b/<boardId>?t=<roleToken>#k=<key>` for a browser, or
/// `bloom://board/join?u=<that link without its fragment>#k=<key>` for Bloom. The key lives only in the fragment, which
/// browsers never send in a request: StripFragment is what may be sent, shown in a log or kept.
internal sealed record ShareLink(string Origin, string BoardId, string Token, byte[] Key)
{
    public const string JoinPrefix = "bloom://board/join";

    /// The web link, key included.
    public string Web => WebWithoutKey + "#k=" + BoardCrypto.EncodeKey(Key);

    /// The web link as it reaches the server (the fragment never does).
    public string WebWithoutKey => $"{Origin}/b/{Uri.EscapeDataString(BoardId)}?t={Uri.EscapeDataString(Token)}";

    /// The Bloom link, key included.
    public string Join => JoinPrefix + "?u=" + Uri.EscapeDataString(WebWithoutKey) + "#k=" + BoardCrypto.EncodeKey(Key);

    public static ShareLink Create(string origin, string boardId, string token, byte[] key)
    {
        if (!TryOrigin(origin, out string? clean)) throw new ArgumentException("Not an http(s) origin.", nameof(origin));
        if (!IsId(boardId)) throw new ArgumentException("Not a board id.", nameof(boardId));
        if (!IsToken(token)) throw new ArgumentException("Not a role token.", nameof(token));
        if (key.Length != BoardCrypto.KeyBytes) throw new ArgumentException("A board key is 32 bytes.", nameof(key));
        return new ShareLink(clean, boardId, token, key);
    }

    /// `uri` without its `#…` fragment: the only form that may go over HTTP or into a log.
    public static string StripFragment(string uri)
    {
        int hash = uri.IndexOf('#', StringComparison.Ordinal);
        return hash < 0 ? uri : uri[..hash];
    }

    /// `uri` for a log: no fragment, and the role token masked.
    public static string ForLog(string uri)
    {
        string bare = StripFragment(uri);
        int t = bare.IndexOf("t=", StringComparison.Ordinal);
        if (t <= 0 || bare[t - 1] is not ('?' or '&')) return bare;
        int end = bare.IndexOf('&', t);
        return bare[..(t + 2)] + "…" + (end < 0 ? "" : bare[end..]);
    }

    /// A web or Bloom link pasted anywhere; false for anything else, a link without a valid key included.
    public static bool TryParse(string? text, [NotNullWhen(true)] out ShareLink? link)
    {
        link = null;
        if (string.IsNullOrWhiteSpace(text) || text.Length > 4096) return false;
        text = text.Trim();
        int hash = text.IndexOf('#', StringComparison.Ordinal);
        if (hash < 0) return false;
        string fragment = text[(hash + 1)..];
        if (!fragment.StartsWith("k=", StringComparison.Ordinal) || !BoardCrypto.TryDecodeKey(fragment[2..], out var key)) return false;
        string bare = text[..hash];
        if (bare.StartsWith(JoinPrefix + "?", StringComparison.OrdinalIgnoreCase))
        {
            string? inner = QueryValue(bare[(JoinPrefix.Length + 1)..], "u");
            if (inner is null || inner.Contains('#', StringComparison.Ordinal)) return false;
            bare = inner;
        }
        if (!Uri.TryCreate(bare, UriKind.Absolute, out var uri) || !TryOrigin(uri.GetLeftPart(UriPartial.Authority), out string? origin)) return false;
        string path = uri.AbsolutePath;
        if (!path.StartsWith("/b/", StringComparison.Ordinal)) return false;
        string boardId = Uri.UnescapeDataString(path[3..]);
        string? token = QueryValue(uri.Query.TrimStart('?'), "t");
        if (!IsId(boardId) || token is null || !IsToken(token)) return false;
        link = new ShareLink(origin, boardId, token, key);
        return true;
    }

    /// The decoded value of `name` in a query string (without its "?"); null when it is not there.
    public static string? QueryValue(string query, string name)
    {
        foreach (string pair in query.Split('&'))
        {
            int eq = pair.IndexOf('=', StringComparison.Ordinal);
            string key = eq < 0 ? pair : pair[..eq];
            if (!string.Equals(key, name, StringComparison.Ordinal)) continue;
            string value = eq < 0 ? "" : pair[(eq + 1)..];
            try
            {
                return Uri.UnescapeDataString(value.Replace('+', ' '));
            }
            catch (UriFormatException)
            {
                return null;
            }
        }
        return null;
    }

    /// A board id: letters, digits, '-' and '_' (1–64), so it is safe in a path, a file name and an AAD label.
    public static bool IsId(string? id) => id is { Length: > 0 and <= 64 } && IsUrlSafe(id);

    /// A role token: 16–128 base64url characters.
    public static bool IsToken(string? token) => token is { Length: >= 16 and <= 128 } && IsUrlSafe(token);

    private static bool IsUrlSafe(string s)
    {
        foreach (char c in s)
            if (!(char.IsAsciiLetterOrDigit(c) || c is '-' or '_')) return false;
        return true;
    }

    /// `scheme://host[:port]` of an https link, or of an http one on this PC (a local test); no path, user or fragment.
    private static bool TryOrigin(string text, [NotNullWhen(true)] out string? origin)
    {
        origin = null;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.UserInfo.Length > 0) return false;
        bool secure = uri.Scheme == Uri.UriSchemeHttps;
        if (!secure && !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)) return false;
        origin = uri.GetLeftPart(UriPartial.Authority);
        return true;
    }
}
