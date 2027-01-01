using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Bloom.Native;

/// Tells of every write in a key under HKEY_CURRENT_USER and below it.
internal sealed class RegistryWatch : IDisposable
{
    private readonly RegistryKey key;
    private readonly AutoResetEvent written = new(false);
    private readonly RegisteredWaitHandle wait;

    private RegistryWatch(RegistryKey key, Action changed)
    {
        this.key = key;
        Ask();
        wait = ThreadPool.RegisterWaitForSingleObject(written, (_, _) =>
        {
            // asked before telling, so that a write during the telling is not missed
            Ask();
            changed();
        }, null, Timeout.Infinite, executeOnlyOnce: false);
    }

    /// `changed` runs on a pool thread. Null: there is no such key, or it is kept from this user.
    public static RegistryWatch? Open(string path, Action changed)
    {
        try
        {
            return Registry.CurrentUser.OpenSubKey(path, RegistryKeyPermissionCheck.Default, RegistryRights.Notify) is { } key ? new RegistryWatch(key, changed) : null;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException or Win32Exception)
        {
            Core.Log.Error("registry news", e);
            return null;
        }
    }

    /// Windows announces one change for each time it is asked.
    private void Ask()
    {
        const int Names = 1, Values = 4, AnyThread = 0x10000000; // REG_NOTIFY_CHANGE_NAME, _LAST_SET, _THREAD_AGNOSTIC
        _ = RegNotifyChangeKeyValue(key.Handle, true, Names | Values | AnyThread, written.SafeWaitHandle, true);
    }

    /// Returns once a call that is running has.
    public void Dispose()
    {
        using var ended = new ManualResetEvent(false);
        if (wait.Unregister(ended)) ended.WaitOne();
        key.Dispose();
        written.Dispose();
    }

    [DllImport("advapi32.dll")] private static extern int RegNotifyChangeKeyValue(SafeRegistryHandle key, bool subtree, int what, SafeWaitHandle changed, bool asynchronous);
}
