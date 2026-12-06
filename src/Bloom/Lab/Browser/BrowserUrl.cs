using System;
using System.IO;

namespace Bloom.Lab;

/// What may be handed to the browser to open: web addresses and local files, never a script or data address.
internal static class BrowserUrl
{
    /// `target` as an address the browser opens: an http(s) or file address as it is, a local path as its file address (a `?query`
    /// after a path stays a query). Throws ArgumentException for any other scheme (javascript:, data:, chrome:, ...).
    public static string Normalize(string target)
    {
        if (string.IsNullOrWhiteSpace(target)) throw new ArgumentException("No address given.", nameof(target));
        if (!IsWindowsPath(target) && Uri.TryCreate(target, UriKind.Absolute, out var uri))
        {
            if (uri.Scheme is "http" or "https" or "file") return uri.AbsoluteUri;
            throw new ArgumentException("Only web and file addresses are opened: " + uri.Scheme, nameof(target));
        }
        int query = target.IndexOf('?');
        string path = query < 0 ? target : target[..query];
        return new Uri(Path.GetFullPath(path)).AbsoluteUri + (query < 0 ? "" : target[query..]);
    }

    /// A drive path (C:\...) or a network path (\\server\...): Uri reads these as file addresses and would escape a `?`.
    private static bool IsWindowsPath(string target) =>
        target.StartsWith(@"\\", StringComparison.Ordinal) || (target.Length >= 2 && char.IsAsciiLetter(target[0]) && target[1] == ':' && (target.Length == 2 || target[2] is '\\' or '/'));
}
