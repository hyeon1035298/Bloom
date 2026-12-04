using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.Search;

/// One file or folder Windows remembers as recently opened.
internal sealed record RecentFile(string Path, bool Folder, DateTime Opened)
{
    private MatchTarget? match;

    /// Matched on its name; made on the first search that asks, then kept with the entry (a snapshot lives until the
    /// folder changes), not again for each keystroke.
    public MatchTarget Match => match ??= new MatchTarget(System.IO.Path.GetFileName(Path.TrimEnd('\\')));

    /// The same file, folder and time (the name it is matched on comes from them).
    public bool Equals(RecentFile? other) => other is not null && Path == other.Path && Folder == other.Folder && Opened == other.Opened;

    public override int GetHashCode() => HashCode.Combine(Path, Folder, Opened);
}

/// Windows' own recent items (%APPDATA%\Microsoft\Windows\Recent\*.lnk, what Explorer's 홈 lists), newest first.
/// Works without Everything. Shortcut IO stays on one background STA; UI reads the previous snapshot.
internal static class RecentFiles
{
    private static readonly BackgroundSnapshot<List<RecentFile>> snapshot = new(new(), Scan, 5000, "recent files", sta: true, unchanged: Unchanged);
    private static DateTime folderStamp;
    private static bool scanned;
    public static event Action? Updated { add => snapshot.Updated += value; remove => snapshot.Updated -= value; }

    public static string Folder => Environment.GetFolderPath(Environment.SpecialFolder.Recent);

    public static List<RecentFile> List(int max = 150)
    {
        if (Demo.On) return new();
        var list = snapshot.Read();
        return max >= list.Count ? list : list.Take(Math.Max(0, max)).ToList();
    }

    public static Task<List<RecentFile>> Refresh() => Demo.On ? Task.FromResult(new List<RecentFile>()) : snapshot.Refresh();

    /// The folder is as last read (or can't be read now): the snapshot stands, and no STA thread is made for it.
    private static bool Unchanged()
    {
        try
        {
            return scanned && Directory.GetLastWriteTimeUtc(Folder) == folderStamp;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return true; // as Scan: what was read stays
        }
    }

    private static List<RecentFile> Scan()
    {
        const int max = 150;
        DateTime stamp;
        try { stamp = Directory.GetLastWriteTimeUtc(Folder); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return snapshot.Current; }
        if (scanned && stamp == folderStamp) return snapshot.Current;
        var list = new List<RecentFile>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var resolver = new LinkResolver();
        IEnumerable<FileInfo> links;
        try
        {
            links = new DirectoryInfo(Folder).EnumerateFiles("*.lnk").OrderByDescending(f => f.LastWriteTimeUtc).Take(max * 2).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return snapshot.Current;
        }
        foreach (var lnk in links)
        {
            if (resolver.Target(lnk.FullName) is not { } target || !seen.Add(target)) continue;
            if (target.StartsWith(@"\\", StringComparison.Ordinal)) continue; // network paths can hang the check below
            bool folder = Directory.Exists(target);
            if (!folder && !File.Exists(target)) continue;
            list.Add(new RecentFile(target, folder, lnk.LastWriteTime));
            if (list.Count >= max) break;
        }
        folderStamp = stamp;
        scanned = true;
        return list;
    }
}
