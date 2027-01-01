using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bloom.Core;

namespace Bloom.Lab;

/// The pictures a run works from, as the canvas shows them until its first pieces are there: the picture put in, or the
/// screens of the site and the moments of the video that measuring left (TasteFiles.Round 0).
internal static class TasteShots
{
    private const int ScreensMax = 3;
    private const string FramesDir = "frames";

    /// Each with its name; none before anything was measured.
    public static IReadOnlyList<(string Name, string File)> Of(LabSession s)
    {
        ArgumentNullException.ThrowIfNull(s);
        string measured = TasteFiles.Round(s, 0);
        return TasteSources.FromKey(s.Options.GetValueOrDefault(TasteSources.OptionKey)) switch
        {
            TasteSource.Picture => s.Inputs.Take(1).Select(i => (Tr("원본", "Original"), Path.Combine(s.Folder, i))).ToList(),
            TasteSource.Video => Named(Path.Combine(measured, FramesDir), "*.png", n => Tr($"장면 {n}", $"Frame {n}")).ToList(),
            _ => [.. Named(measured, "desktop-*.png", n => Tr($"화면 {n}", $"Screen {n}")).Take(ScreensMax), .. Named(measured, "phone-*.png", _ => Tr("휴대폰", "Phone")).Take(1)],
        };
    }

    private static IEnumerable<(string Name, string File)> Named(string folder, string pattern, Func<int, string> name)
    {
        if (!Directory.Exists(folder)) return [];
        try
        {
            return Directory.GetFiles(folder, pattern).Order(StringComparer.OrdinalIgnoreCase).Select((f, i) => (name(i + 1), f));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("taste shots", e);
            return [];
        }
    }
}
