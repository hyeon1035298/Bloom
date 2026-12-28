using System;
using System.Linq;

namespace Bloom.Search;

/// Folders whose files are other programs' business: their data, recycle bins, package stores, temporary files. The
/// launcher's file rows and the file view's list of what changed last come from none of them.
internal static class NoiseFolders
{
    private static readonly string[] Parts =
        [@"\AppData\", @"\$Recycle.Bin\", @"\Windows\WinSxS\", @"\node_modules\", @"\.git\", @"\Library\PackageCache\", @"\Temp\"];

    /// Put after a search, it makes Everything leave them out. It makes the path of every match for it: cheap after a word,
    /// not after a search that a great many files match (EverythingClient.OutsideNoise).
    public static readonly string Without = string.Concat(Parts.Select(p => " !" + p));

    /// Whether what lies in `folder` lies in one of them.
    public static bool Hold(string folder)
    {
        foreach (string part in Parts)
            if (folder.Contains(part, StringComparison.OrdinalIgnoreCase) || folder.AsSpan().EndsWith(part.AsSpan(..^1), StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }
}
