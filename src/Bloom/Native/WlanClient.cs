using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Bloom.Native;

/// A connection to Windows' Wi-Fi service (wlanapi), with the calls and structures Wifi, WifiAttempt and WifiWatch use.
internal sealed unsafe class WlanClient : IDisposable
{
    public IntPtr Handle { get; }

    /// Held for as long as Windows may call it.
    private NotificationProc? listener;

    private WlanClient(IntPtr handle) => Handle = handle;

    /// Null: the service does not run, as on a PC without Wi-Fi.
    public static WlanClient? Open()
    {
        const int ServiceNotActive = 1062;
        int answer = WlanOpenHandle(2 /* Windows Vista and later */, IntPtr.Zero, out _, out IntPtr handle);
        if (answer == ServiceNotActive) return null;
        Check(answer);
        return new WlanClient(handle);
    }

    public static void Check(int answer)
    {
        if (answer != 0) throw new Win32Exception(answer);
    }

    /// Tells of the connections, the scans and the adapters, on threads of Windows'. This kind of news is open to every
    /// program; the one with the signal's strength needs the user's consent to location.
    public void Listen(NotificationProc tell)
    {
        listener = tell;
        Check(WlanRegisterNotification(Handle, SourceAcm, false, tell, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero));
    }

    /// Returns once a call that is running has.
    public void Dispose()
    {
        if (listener is not null) _ = WlanRegisterNotification(Handle, 0, false, null, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        listener = null;
        _ = WlanCloseHandle(Handle, IntPtr.Zero);
    }

    public const uint SourceAcm = 8; // WLAN_NOTIFICATION_SOURCE_ACM

    // WLAN_NOTIFICATION_ACM
    public const int ScanComplete = 7, ScanFail = 8, ConnectionStart = 9, ConnectionComplete = 10, ConnectionAttemptFail = 11,
        InterfaceArrival = 13, InterfaceRemoval = 14, ProfileChange = 15, Disconnected = 21, ScanListRefresh = 26;

    public delegate void NotificationProc(Notification* news, IntPtr context);

    [StructLayout(LayoutKind.Sequential)]
    public struct Notification // WLAN_NOTIFICATION_DATA
    {
        public uint Source;
        public int Code;
        public Guid Adapter;
        public int Size;
        public IntPtr Data;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Ssid // DOT11_SSID
    {
        public uint Length;
        public fixed byte Bytes[32];
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Connection // WLAN_CONNECTION_NOTIFICATION_DATA, its profile's text left out
    {
        public int Mode;
        public fixed char Profile[256];
        public Ssid Ssid;
        public int BssType, Secured, Reason, Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Adapter // WLAN_INTERFACE_INFO
    {
        public Guid Id;
        public fixed char Name[256];
        public int State;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Network // WLAN_AVAILABLE_NETWORK
    {
        public fixed char Profile[256];
        public Ssid Ssid;
        public int BssType, Bssids, Connectable, NotConnectableReason, PhyTypeCount;
        public fixed int PhyTypes[8];
        public int MorePhyTypes, Signal, Secured, Auth, Cipher, Flags, Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ConnectionParameters // WLAN_CONNECTION_PARAMETERS
    {
        public int Mode;
        public char* Profile;
        public Ssid* Ssid;
        public IntPtr Bssids;
        public int BssType, Flags;
    }

    [DllImport("wlanapi.dll")] private static extern int WlanOpenHandle(uint clientVersion, IntPtr reserved, out uint version, out IntPtr client);
    [DllImport("wlanapi.dll")] private static extern int WlanCloseHandle(IntPtr client, IntPtr reserved);
    [DllImport("wlanapi.dll")] private static extern int WlanRegisterNotification(IntPtr client, uint source, bool ignoreDuplicate, NotificationProc? callback, IntPtr context, IntPtr reserved, IntPtr previous);
    [DllImport("wlanapi.dll")] public static extern void WlanFreeMemory(IntPtr memory);

    /// Both lists begin with their length and a number nobody needs, 8 bytes, and are given back with WlanFreeMemory.
    [DllImport("wlanapi.dll")] public static extern int WlanEnumInterfaces(IntPtr client, IntPtr reserved, out IntPtr list);
    [DllImport("wlanapi.dll")] public static extern int WlanGetAvailableNetworkList(IntPtr client, in Guid adapter, uint flags, IntPtr reserved, out IntPtr list);

    [DllImport("wlanapi.dll")] public static extern int WlanScan(IntPtr client, in Guid adapter, IntPtr ssid, IntPtr data, IntPtr reserved);
    [DllImport("wlanapi.dll")] public static extern int WlanConnect(IntPtr client, in Guid adapter, in ConnectionParameters how, IntPtr reserved);
    [DllImport("wlanapi.dll")] public static extern int WlanDisconnect(IntPtr client, in Guid adapter, IntPtr reserved);
    [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)] public static extern int WlanDeleteProfile(IntPtr client, in Guid adapter, string profile, IntPtr reserved);
    [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)] public static extern int WlanSaveTemporaryProfile(IntPtr client, in Guid adapter, string profile, IntPtr security, uint flags, bool overwrite, IntPtr reserved);
}
