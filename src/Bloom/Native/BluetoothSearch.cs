using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using static Bloom.Native.WinRt;

namespace Bloom.Native;

/// Searches for Bluetooth devices in pairing mode until it is disposed. That takes the radio's time: sound over Bluetooth can
/// stutter, so search only while the user looks at the list.
internal sealed unsafe class BluetoothSearch : IDisposable
{
    private readonly Lock gate = new();
    private readonly Action<List<BluetoothDevice>> found;
    private readonly BluetoothReach reach = new();
    /// An update names only what changed, so the devices (DeviceInformation) are kept to read them whole.
    private readonly Dictionary<string, IntPtr> known = [];
    private readonly BluetoothWatcher watcher;
    private bool over;

    /// `found` gets the whole list with every change to it, on threads of Windows'.
    public BluetoothSearch(Action<List<BluetoothDevice>> found)
    {
        this.found = found;
        watcher = new BluetoothWatcher(paired: false, Here, Updated, Gone);
    }

    private void Here(IntPtr info)
    {
        lock (gate)
        {
            if (over) return;
            string id = GetString(info, First);
            if (known.Remove(id, out IntPtr old)) Marshal.Release(old);
            Marshal.AddRef(info);
            known[id] = info;
            Tell(info);
        }
    }

    private void Updated(IntPtr update)
    {
        lock (gate)
        {
            if (over || !known.TryGetValue(GetString(update, First), out IntPtr info)) return;
            Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Slot(info, First + 6))(info, update)); // Update
            Tell(info);
        }
    }

    private void Tell(IntPtr info)
    {
        var (device, classic) = BluetoothDevices.Read(info);
        reach.Here(device, classic);
        found(reach.Shown());
    }

    private void Gone(IntPtr update)
    {
        lock (gate)
        {
            string id = GetString(update, First);
            if (over || !known.Remove(id, out IntPtr info)) return;
            Marshal.Release(info);
            reach.Gone(id);
            found(reach.Shown());
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (over) return;
            over = true;
            foreach (IntPtr info in known.Values) Marshal.Release(info);
            known.Clear();
        }
        // not under the gate: a call that is running waits for it
        watcher.Dispose();
    }
}
