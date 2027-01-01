using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Enumeration;

namespace Bloom.Search;

/// What stands in a folder now, for its preview: how much there is and what changed last. It reads the disk and is asked
/// for beside the UI thread.
internal sealed record FolderLook(int Count, bool More, IReadOnlyList<FolderLook.Entry> Latest)
{
    internal readonly record struct Entry(string Path, bool Folder, DateTime Changed);

    /// A folder is counted no further than this: `More` says there is more in it.
    private const int MostCounted = 5000;
    private static readonly TimeSpan Longest = TimeSpan.FromMilliseconds(200);

    /// A folder closed to the user is an error and not an empty one.
    private static readonly EnumerationOptions Shown = new() { AttributesToSkip = FileAttributes.Hidden | FileAttributes.System, IgnoreInaccessible = false };

    /// The folder's own entries, hidden ones aside, and of them the `latest` changed last, newest first. Null: it cannot be read.
    public static FolderLook? Of(string folder, int latest)
    {
        if (folder.Length == 0) return null;
        var newest = new List<Entry>(latest + 1);
        int count = 0;
        var time = Stopwatch.StartNew();
        // the name is made a string only for what is among the newest: a folder of thousands leaves no thousands of them
        void See(ref FileSystemEntry e)
        {
            var at = e.LastWriteTimeUtc.LocalDateTime;
            if (newest.Count == latest && at <= newest[^1].Changed) return;
            int place = newest.FindIndex(n => n.Changed < at);
            newest.Insert(place < 0 ? newest.Count : place, new Entry(e.ToSpecifiedFullPath(), e.IsDirectory, at));
            if (newest.Count > latest) newest.RemoveAt(latest);
        }
        try
        {
            foreach (bool _ in new FileSystemEnumerable<bool>(folder, (ref FileSystemEntry e) =>
            {
                See(ref e);
                return true;
            }, Shown))
            {
                count++;
                if (count >= MostCounted || time.Elapsed > Longest) return new FolderLook(count, true, newest);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        return new FolderLook(count, false, newest);
    }
}
