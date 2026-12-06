using System;
using System.IO;
using System.Linq;

namespace Bloom.Lab;

/// Which files Extract Taste takes as a picture and as a video: what the AI and the browser's video player can read.
internal static class TasteMedia
{
    private static readonly string[] Pictures = [".png", ".jpg", ".jpeg", ".gif", ".webp"];
    private static readonly string[] Videos = [".mp4", ".webm", ".mov", ".m4v", ".ogv"];

    /// The kind of source `file` is, or null when it is neither.
    public static TasteSource? Kind(string file)
    {
        string ext = Path.GetExtension(file).ToLowerInvariant();
        if (Pictures.Contains(ext)) return TasteSource.Picture;
        return Videos.Contains(ext) ? TasteSource.Video : null;
    }

    /// The first of `files` that is a `kind` file, or null.
    public static string? First(System.Collections.Generic.IEnumerable<string> files, TasteSource kind) =>
        files.FirstOrDefault(f => Kind(f) == kind);

    /// An OpenFileDialog filter for the kind.
    public static string Filter(TasteSource kind) => kind == TasteSource.Picture
        ? Tr("이미지", "Pictures") + "|" + Patterns(Pictures)
        : Tr("영상", "Videos") + "|" + Patterns(Videos);

    private static string Patterns(string[] extensions) => string.Join(";", extensions.Select(e => "*" + e));

    /// The extensions as a short list for a hint ("PNG, JPG, GIF, WebP").
    public static string Names(TasteSource kind) => kind == TasteSource.Picture ? "PNG, JPG, GIF, WebP" : "MP4, WebM, MOV";

    /// What the address box holds as a web address to measure: http(s) kept, "example.com" given https://; null when it is
    /// no address (blank, spaces inside, another scheme, a host with no dot other than localhost).
    public static string? Address(string text)
    {
        text = text.Trim();
        if (text.Length == 0 || text.Any(char.IsWhiteSpace)) return null;
        if (!Uri.TryCreate(text.Contains("://") ? text : "https://" + text, UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return null;
        return uri.Host.Contains('.', StringComparison.Ordinal) || uri.Host == "localhost" ? uri.AbsoluteUri : null;
    }

    /// The name a session of this address carries: its host without "www.".
    public static string Host(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Host.Length > 0
            ? (uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host[4..] : uri.Host)
            : address;
}
