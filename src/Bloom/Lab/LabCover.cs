using System;
using System.IO;
using System.Linq;

namespace Bloom.Lab;

/// The picture that stands for a session in the lab's lists: what it made where that says more (the framed capture, the
/// style's canvas), else what went into it. Only files the session has; null for one with no picture (a font measured,
/// nothing put in yet).
internal static class LabCover
{
    /// A small copy of a session's result, written by a screen whose result is no file of its own (Device Frames before
    /// PNG 저장).
    public const string FileName = "cover.png";

    public static string Path(LabSession s) => System.IO.Path.Combine(s.Folder, FileName);

    public static string? Of(LabSession s)
    {
        if (s.Folder.Length == 0) return null;
        string cover = Path(s);
        if (File.Exists(cover)) return cover;
        if (s.Kind == LabKind.Taste && File.Exists(TasteFiles.Preview(s))) return TasteFiles.Preview(s);
        if (s.Kind == LabKind.Frames && s.Results.LastOrDefault() is { } made && Full(s, made.Path) is { } png) return png;
        if (s.Inputs.Select(i => Full(s, i)).FirstOrDefault(f => f is not null && PictureFiles.IsPictureName(f)) is { } input) return input;
        return s.Kind == LabKind.Taste ? Measured(s) : null;
    }

    /// The first picture measuring a site left.
    private static string? Measured(LabSession s)
    {
        string first = TasteFiles.Round(s, 0);
        try
        {
            return Directory.Exists(first) ? Directory.EnumerateFiles(first, "*.png").Order(StringComparer.OrdinalIgnoreCase).FirstOrDefault() : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string? Full(LabSession s, string relative)
    {
        string file = System.IO.Path.Combine(s.Folder, relative);
        return File.Exists(file) ? file : null;
    }
}
