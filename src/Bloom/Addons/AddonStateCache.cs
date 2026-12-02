using System;
using System.IO;

namespace Bloom.Addons;

/// One state file the host or runtime writes, parsed again only when it changed: the settings page asks for each
/// add-on's status on every redraw (four times a second while a download runs), and the file is rewritten far less
/// often. A change is told by the file's write time, creation time (a file renamed over it) and length; a file that is
/// missing or can't be read is null, as AddonHub.ReadState gives, and is looked at again on the next call.
internal sealed class AddonStateCache<T> where T : class
{
    private readonly object gate = new();
    private (DateTime written, DateTime created, long length) seen;
    private T? last;

    public T? Read(string file)
    {
        var info = new FileInfo(file);
        if (!info.Exists)
        {
            lock (gate) last = null;
            return null;
        }
        var key = (info.LastWriteTimeUtc, info.CreationTimeUtc, info.Length);
        lock (gate)
            if (last is not null && seen == key) return last;
        var read = AddonHub.ReadState<T>(file);
        lock (gate) (seen, last) = (key, read);
        return read;
    }
}
