using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace Bloom.Ai;

/// One signal to leave the quiet interval. Watch only the session records, never Claude's project
/// tree or a whole account. A missing folder needs just its name in the parent until it appears.
internal sealed class SessionChanges(Action wake) : IDisposable
{
    private readonly List<FileSystemWatcher> watches = [];
    private int signalled;

    public bool Ready { get; private set; } = true;

    /// Called before listing the folder, on the same worker. A failed subscription keeps the short poll.
    public void Watch(string home, bool codex)
    {
        if (!Ready) return;
        try
        {
            string dir = Path.Combine(home, "sessions");
            if (Path.IsPathFullyQualified(dir) && !dir.StartsWith(@"\\", StringComparison.Ordinal))
            {
                if (Directory.Exists(dir))
                {
                    Listen(dir, codex ? "*" : "*.json", NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite
                        | (codex ? NotifyFilters.DirectoryName : 0), codex);
                    return;
                }
                string missing = Directory.Exists(home) ? dir : Path.TrimEndingDirectorySeparator(home);
                if (Path.GetDirectoryName(missing) is { } parent && Directory.Exists(parent))
                {
                    Listen(parent, Path.GetFileName(missing), NotifyFilters.DirectoryName, false);
                    if (Directory.Exists(missing)) Signal(); // created just before the subscription
                    return;
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or System.ComponentModel.Win32Exception)
        {
            // This account may be offline or Windows may have run out of handles.
        }
        Ready = false;
    }

    /// A folder of session records under any name, projects in folders below it. While it is missing, the nearest folder
    /// above it that is there tells when the next part of the path appears: a CLI that isn't installed costs no short poll.
    public void WatchTree(string folder, string filter)
    {
        if (!Ready) return;
        try
        {
            if (Directory.Exists(folder))
            {
                Listen(folder, filter, NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite, true);
                return;
            }
            string missing = Path.TrimEndingDirectorySeparator(folder);
            while (Path.GetDirectoryName(missing) is { } parent)
            {
                if (Directory.Exists(parent))
                {
                    Listen(parent, Path.GetFileName(missing), NotifyFilters.DirectoryName, false);
                    if (Directory.Exists(missing)) Signal(); // created just before the subscription
                    return;
                }
                missing = parent;
            }
            return; // its drive is away: the usual looks find it again
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or System.ComponentModel.Win32Exception)
        {
            // The folder went away in between, or Windows may have run out of handles.
        }
        Ready = false;
    }

    private void Listen(string folder, string filter, NotifyFilters changes, bool recursive)
    {
        var watch = new FileSystemWatcher(folder, filter)
        {
            NotifyFilter = changes,
            IncludeSubdirectories = recursive,
            InternalBufferSize = 4096,
        };
        watches.Add(watch);
        watch.Created += Changed;
        watch.Deleted += Changed;
        watch.Changed += Changed;
        watch.Renamed += Changed;
        watch.Error += (_, _) => Signal(); // including a buffer overflow: read the folders again
        watch.EnableRaisingEvents = true;
    }

    private void Changed(object sender, FileSystemEventArgs e) => Signal();

    private void Signal()
    {
        if (Interlocked.Exchange(ref signalled, 1) == 0) wake();
    }

    public void Dispose()
    {
        Interlocked.Exchange(ref signalled, 1);
        foreach (var watch in watches) watch.Dispose();
        watches.Clear();
    }
}
