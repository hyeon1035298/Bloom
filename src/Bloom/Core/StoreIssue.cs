using System;
using System.Collections.Generic;
using System.IO;

namespace Bloom.Core;

/// Failures a background store cannot show itself. One notice per file and run, even when a save keeps retrying.
internal static class StoreIssue
{
    private static readonly HashSet<string> Reported = new(StringComparer.OrdinalIgnoreCase);
    internal static event Action<string, bool, string?>? Found;

    public static void Report(string file, bool writing = false, string? copy = null)
    {
        if (Found is not { } report) return;
        lock (Reported)
            if (!Reported.Add(Path.GetFullPath(file))) return;
        report(file, writing, copy);
    }

    /// A damaged file may be replaced only once there is a complete copy. Never overwrite an earlier recovery copy.
    public static bool KeepBroken(string file)
    {
        string copy = file + ".broken";
        if (File.Exists(copy)) copy = file + "." + Guid.NewGuid().ToString("N") + ".broken";
        try
        {
            File.Copy(file, copy);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("keeping " + Path.GetFileName(file) + ", not saving over it", e);
            Report(file);
            return false;
        }
        Report(file, copy: copy);
        return true;
    }
}
