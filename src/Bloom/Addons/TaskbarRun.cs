using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using Bloom.Core;
using Bloom.Native;

namespace Bloom.Addons;

/// A run of the bundled taskbar whose programs were checked before its start and are held open from then on,
/// including while the bar is replaced. A host the last Bloom left running is bound to the same check when the start
/// hands over to it: Windows lets nobody rewrite the file of a running program, and every proof compares the host's
/// image path with the checked file.
internal sealed class TaskbarRun : IDisposable
{
    internal const string Host = "PillTaskbarHost.exe";
    internal const string Page = "PillPages.exe";
    private readonly List<FileStream> programs = [];
    private readonly AddonManifest manifest;
    private volatile Process? host;

    private TaskbarRun(string folder, AddonManifest manifest) => (Folder, this.manifest) = (folder, manifest);

    internal string Folder { get; }
    internal int HostId { get; private set; }
    internal long Started { get; private set; }

    /// An older package or a sharing violation must not keep the user's taskbar from starting, only from writing.
    internal static TaskbarRun? Pin(string exe, AddonManifest? package)
    {
        if (package is not { Id: AddonProtocol.Id } m || !Path.IsPathFullyQualified(exe) ||
            !Same(m.HostExe, Host) || !Same(Path.GetFileName(exe), m.HostExe) || !m.Files.ContainsKey(m.HostExe) ||
            !m.Files.ContainsKey(AddonProtocol.StandInExe) || !m.Files.ContainsKey(Page) || !m.Files.ContainsKey("PillGuard.exe")) return null;
        var run = new TaskbarRun(Path.GetDirectoryName(exe)!, m);
        try
        {
            if (run.Listed())
            {
                foreach (var (name, digest) in m.Files)
                {
                    if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) continue;
                    var file = File.Open(Path.Combine(run.Folder, name), FileMode.Open, FileAccess.Read, FileShare.Read);
                    run.programs.Add(file);
                    if (!Same(Convert.ToHexString(SHA256.HashData(file)), digest)) throw new InvalidDataException("taskbar program has changed");
                }
                return run;
            }
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or CryptographicException)
        {
            Log.Write("taskbar chat: cannot verify programs (" + e.GetType().Name + ")");
        }
        run.Dispose();
        return null;
    }

    private static bool Same(string? x, string y) => string.Equals(x, y, StringComparison.OrdinalIgnoreCase);

    // The shipped taskbar layout is flat. Never trust an extra DLL, an alternate directory or a redirected file.
    private bool Listed()
    {
        var folder = new DirectoryInfo(Folder);
        if ((folder.Attributes & FileAttributes.ReparsePoint) != 0) return false;
        foreach (var item in folder.EnumerateFileSystemInfos())
            if ((item.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0 ||
                (!Same(item.Name, AddonManifest.FileName) && !manifest.Files.ContainsKey(item.Name))) return false;
        return true;
    }

    internal void Launched(Process process)
    {
        try
        {
            HostId = process.Id;
            Started = Win32.ProcessStarted(process.SafeHandle);
            if (Started > 0) host = process;
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception)
        {
            // The host exited during startup. Ended releases the files.
        }
    }

    internal bool Live()
    {
        try
        {
            return host is { HasExited: false } && Listed();
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or UnauthorizedAccessException or Win32Exception)
        {
            return false;
        }
    }

    public void Dispose()
    {
        host = null; // The runner owns the process.
        foreach (var file in programs) file.Dispose();
        programs.Clear();
    }
}
