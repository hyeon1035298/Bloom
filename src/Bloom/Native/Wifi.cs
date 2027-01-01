using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using static Bloom.Native.WlanClient;

namespace Bloom.Native;

/// Why there is no list of networks.
internal enum WifiNoList
{
    /// Windows keeps it back until the user lets apps know where the PC is.
    Location,
    /// Windows gave an error, as for a device that does not work.
    Failed,
}

/// Wi-Fi: the adapters and what they are on, the networks in reach, leaving and forgetting one. Joining is WifiAttempt, the
/// radio's own switch SystemControl. Since Windows 11 24H2 the networks in reach say where the PC is: Networks and Scan need
/// the user's consent to location, Adapters does not. All of it blocks.
internal static unsafe class Wifi
{
    private const int AccessDenied = 5;

    /// Empty where the PC has no Wi-Fi adapter that works, or Windows' Wi-Fi service does not run.
    public static List<WifiAdapter> Adapters()
    {
        var adapters = new List<WifiAdapter>();
        try
        {
            using var client = Open();
            if (client is null) return adapters;
            Check(WlanEnumInterfaces(client.Handle, IntPtr.Zero, out IntPtr list));
            try
            {
                var first = (Adapter*)(list + 8);
                for (int i = 0, n = *(int*)list; i < n; i++) adapters.Add(Of(first + i));
            }
            finally
            {
                WlanFreeMemory(list);
            }
        }
        catch (Exception e) when (IsWindows(e))
        {
            Core.Log.Error("Wi-Fi adapters", e);
        }
        return adapters;
    }

    private static WifiAdapter Of(Adapter* adapter)
    {
        var link = adapter->State switch // WLAN_INTERFACE_STATE
        {
            0 /* not ready */ => WifiLink.Off,
            1 => WifiLink.Connected,
            5 or 6 or 7 /* associating, discovering, authenticating */ => WifiLink.Connecting,
            _ => WifiLink.Disconnected,
        };
        (string Name, int? Bars)? on = null;
        if (link == WifiLink.Connected)
        {
            try
            {
                on = NetworkProfiles.WifiOf(adapter->Id);
            }
            catch (Exception e)
            {
                Core.Log.Error("Wi-Fi network", e); // connected all the same, to one without a name
            }
        }
        return new WifiAdapter(adapter->Id, new string(adapter->Name), link, on?.Name, on?.Bars);
    }

    /// The adapter to show and use: the connected one, else the first; null: none.
    public static WifiAdapter? Shown(List<WifiAdapter> all) => all.Find(a => a.Link == WifiLink.Connected) ?? (all.Count > 0 ? all[0] : null);

    /// The networks in reach as Windows last heard them, or why there is no list. Windows can ask the user for their
    /// consent to location here, once.
    public static (List<WifiNetwork>? Networks, WifiNoList Why) Networks(Guid adapter)
    {
        if (LocationDenied()) return (null, WifiNoList.Location);
        try
        {
            using var client = Must();
            Check(WlanGetAvailableNetworkList(client.Handle, adapter, 0, IntPtr.Zero, out IntPtr list));
            try
            {
                var entries = new List<WifiNetwork>();
                var first = (Network*)(list + 8);
                for (int i = 0, n = *(int*)list; i < n; i++)
                    if (first[i].BssType == Infrastructure) entries.Add(Of(first + i));
                return (WifiNetwork.Merged(entries), default);
            }
            finally
            {
                WlanFreeMemory(list);
            }
        }
        catch (Win32Exception e) when (e.NativeErrorCode == AccessDenied)
        {
            return (null, WifiNoList.Location); // location can be off for the whole PC while the app's own consent stands
        }
        catch (Exception e) when (IsWindows(e))
        {
            Core.Log.Error("Wi-Fi networks", e);
            return (null, WifiNoList.Failed);
        }
    }

    private static WifiNetwork Of(Network* network)
    {
        var ssid = new ReadOnlySpan<byte>(network->Ssid.Bytes, (int)Math.Min(network->Ssid.Length, 32));
        const int IsConnected = 1, HasProfile = 2;
        return new WifiNetwork(Convert.ToHexString(ssid), Encoding.UTF8.GetString(ssid), WifiProfile.SecurityOf(network->Auth, network->Cipher), network->Signal,
            (network->Flags & HasProfile) != 0 ? new string(network->Profile) : null, (network->Flags & IsConnected) != 0);
    }

    /// Has the adapter listen for networks anew. Returns at once: WifiWatch tells when the list is another one, after some
    /// four seconds. False: Windows did not begin.
    public static bool Scan(Guid adapter) => !LocationDenied() && Do("scan", client => WlanScan(client.Handle, adapter, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero));

    /// Windows does not go back to the network by itself then.
    public static bool Leave(Guid adapter) => Do("leave", client => WlanDisconnect(client.Handle, adapter, IntPtr.Zero));

    /// Deletes a stored connection with its password.
    public static bool Forget(Guid adapter, string profile) => Do("forget", client => WlanDeleteProfile(client.Handle, adapter, profile, IntPtr.Zero));

    private static bool Do(string what, Func<WlanClient, int> call)
    {
        try
        {
            using var client = Must();
            Check(call(client));
            return true;
        }
        catch (Exception e) when (IsWindows(e))
        {
            Core.Log.Error("Wi-Fi " + what, e);
            return false;
        }
    }

    /// For what only makes sense with an adapter there.
    private static WlanClient Must() => Open() ?? throw new Win32Exception(1062 /* the service does not run */);

    /// wlanapi.dll is missing where Windows is a server without the feature.
    internal static bool IsWindows(Exception e) => e is Win32Exception or DllNotFoundException or EntryPointNotFoundException;

    /// The user or an administrator keeps the networks from apps. Never makes Windows ask.
    private static bool LocationDenied()
    {
        const int AskFirst = 3, Allowed = 4; // AppCapabilityAccessStatus
        IntPtr name = IntPtr.Zero, statics = IntPtr.Zero, capability = IntPtr.Zero;
        try
        {
            WinRt.KeepMta();
            statics = WinRt.Factory("Windows.Security.Authorization.AppCapabilityAccess.AppCapability", new Guid("7c353e2a-46ee-44e5-af3d-6ad3fc49bd22"));
            name = WinRt.HString("wiFiControl");
            WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)WinRt.Slot(statics, WinRt.First + 2))(statics, name, &capability)); // Create
            return WinRt.GetInt(capability, WinRt.First + 3) is not (AskFirst or Allowed); // CheckAccess
        }
        catch (Exception e)
        {
            Core.Log.Error("Wi-Fi location access", e);
            return false; // the list itself tells
        }
        finally
        {
            if (capability != IntPtr.Zero) Marshal.Release(capability);
            if (statics != IntPtr.Zero) Marshal.Release(statics);
            WinRt.FreeHString(name);
        }
    }

    public const int Infrastructure = 1; // dot11_BSS_type_infrastructure
}
