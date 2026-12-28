using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace Bloom.Native;

/// A drive with a letter: `Root` is C:\, `Label` "" where the user gave it none, the sizes in bytes and `Free` what this user
/// may still fill.
internal sealed record PcDrive(string Root, string Label, bool Removable, long Total, long Free)
{
    /// The PC's own drives and the removable ones that have something in them. A network drive is never asked: one out of
    /// reach takes many seconds to say so. Blocks: a sleeping disk is woken.
    public static List<PcDrive> Read()
    {
        var drives = new List<PcDrive>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            // its kind is known without asking the drive itself
            if (drive.DriveType is not (DriveType.Fixed or DriveType.Removable)) continue;
            try
            {
                drives.Add(new PcDrive(drive.Name, drive.VolumeLabel, drive.DriveType == DriveType.Removable, drive.TotalSize, drive.AvailableFreeSpace));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                /* nothing is in it, or it is locked */
            }
        }
        return drives;
    }

    /// Tells, on a thread of its own, when a drive came or went. The room on them is announced nowhere.
    public static IDisposable Watch(Action changed) => new BroadcastWatch((message, what, device) =>
    {
        const int WM_DEVICECHANGE = 0x0219, Arrived = 0x8000, Removed = 0x8004, Volume = 2; // DBT_DEVICEARRIVAL, DBT_DEVICEREMOVECOMPLETE, DBT_DEVTYP_VOLUME
        // DEV_BROADCAST_HDR: its size, then the kind of device
        if (message == WM_DEVICECHANGE && what is Arrived or Removed && device != IntPtr.Zero && Marshal.ReadInt32(device, 4) == Volume) changed();
    });
}
