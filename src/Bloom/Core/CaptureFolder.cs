using System;
using System.Globalization;
using System.IO;

namespace Bloom.Core;

/// Where captures are saved without a question, and the names they get there.
internal static class CaptureFolder
{
    /// The folder picked in the settings while 캡처 바로 저장 is on; else (and until one is picked) the Screenshots folder.
    public static string Current => Of(Settings.Current.CaptureQuickSave, Settings.Current.CaptureFolder);

    internal static string Of(bool quickSave, string? picked, string? screenshots = null)
    {
        string dir = quickSave && !string.IsNullOrWhiteSpace(picked) ? picked : screenshots ?? Paths.Screenshots;
        return Path.IsPathFullyQualified(dir) ? dir : "";
    }

    /// "Bloom <date> <time>.png".
    public static string FileName(DateTime at) => "Bloom " + at.ToString("yyyy-MM-dd HHmmss", CultureInfo.InvariantCulture) + ".png";

    /// That name in `dir`, " (2)" … when it is taken.
    public static string FreeFile(string dir, DateTime at)
    {
        string name = FileName(at), file = Path.Combine(dir, name);
        for (int i = 2; File.Exists(file); i++) file = Path.Combine(dir, $"{Path.GetFileNameWithoutExtension(name)} ({i}).png");
        return file;
    }
}
