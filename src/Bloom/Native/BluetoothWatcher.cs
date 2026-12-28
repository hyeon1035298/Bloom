using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using static Bloom.Native.WinRt;

namespace Bloom.Native;

/// Windows' DeviceWatcher over the paired Bluetooth devices, or over those in reach that can be paired: for the latter the
/// radio searches as long as this is kept, some 30 seconds at most.
internal sealed unsafe class BluetoothWatcher : IDisposable
{
    // TypedEventHandler<DeviceWatcher, DeviceInformation> and <DeviceWatcher, DeviceInformationUpdate>
    private static readonly Guid Added = new("03c5a07b-990c-5d09-b0b8-5734eaa38222"), Changed = new("906f1254-79ad-54fc-93c4-cdb99b437899");

    private readonly List<IntPtr> held = [];
    private readonly List<WinRtSubscription> events = [];
    private IntPtr watcher;

    /// They run on threads of Windows', with a DeviceInformation for `added` and a DeviceInformationUpdate for the others,
    /// and one can still come after this was disposed.
    public BluetoothWatcher(bool paired, Action<IntPtr> added, Action<IntPtr> updated, Action<IntPtr> removed)
    {
        try
        {
            watcher = BluetoothDevices.Watcher(paired, held);
            events.Add(new(watcher, First, First + 1, Added, (_, info) => added(info)));
            events.Add(new(watcher, First + 2, First + 3, Changed, (_, update) => updated(update)));
            events.Add(new(watcher, First + 4, First + 5, Changed, (_, update) => removed(update)));
            Check(((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(watcher, First + 11))(watcher)); // Start
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        if (watcher != IntPtr.Zero) _ = ((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(watcher, First + 12))(watcher); // Stop, which one that never started refuses
        watcher = IntPtr.Zero;
        events.ForEach(e => e.Dispose());
        events.Clear();
        ReleaseAll(held);
    }
}
