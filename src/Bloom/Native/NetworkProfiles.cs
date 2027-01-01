using System;
using System.Collections.Generic;
using static Bloom.Native.WinRt;

namespace Bloom.Native;

/// Windows' connection profiles (Windows.Networking.Connectivity): which network a Wi-Fi adapter is on, from the one place
/// that tells it without the user's consent to location, and which adapter the internet comes through.
internal static class NetworkProfiles
{
    private static readonly Guid IID_INetworkInformationStatics = new("5074f851-950d-4165-9c15-365619481eea");
    private static readonly Guid IID_IConnectionProfile2 = new("e2045145-4c9f-400c-9150-7ec7d6e2888a");

    /// The name and the bars (0 to 5) of the network a Wi-Fi adapter is on, null where Windows does not say.
    public static (string Name, int? Bars)? WifiOf(Guid adapter)
    {
        var held = new List<IntPtr>();
        try
        {
            var profiles = Items(Keep(held, Call(Statics(held), First))); // GetConnectionProfiles
            foreach (IntPtr profile in profiles) Keep(held, profile);
            foreach (IntPtr profile in profiles)
            {
                IntPtr more = Keep(held, As(profile, IID_IConnectionProfile2));
                if (!GetBool(more, First + 1) || AdapterOf(profile, held) != adapter) continue; // get_IsWlanConnectionProfile
                IntPtr details = Keep(held, Call(more, First + 3)); // get_WlanConnectionProfileDetails
                string name = details == IntPtr.Zero ? "" : GetString(details, First); // GetConnectedSsid
                if (name.Length == 0) continue;
                IntPtr bars = Keep(held, Call(more, First + 5)); // GetSignalBars: a byte, or nothing
                return (name, bars == IntPtr.Zero ? null : GetByte(bars, First));
            }
            return null;
        }
        finally
        {
            ReleaseAll(held);
        }
    }

    /// The adapter the internet comes through; null: the PC is offline.
    public static Guid? Internet()
    {
        var held = new List<IntPtr>();
        try
        {
            IntPtr profile = Keep(held, Call(Statics(held), First + 1)); // GetInternetConnectionProfile
            return profile == IntPtr.Zero ? null : AdapterOf(profile, held);
        }
        finally
        {
            ReleaseAll(held);
        }
    }

    private static IntPtr Statics(List<IntPtr> held)
    {
        KeepMta();
        return Keep(held, Factory("Windows.Networking.Connectivity.NetworkInformation", IID_INetworkInformationStatics));
    }

    private static Guid? AdapterOf(IntPtr profile, List<IntPtr> held)
    {
        IntPtr adapter = Keep(held, Call(profile, First + 5)); // get_NetworkAdapter
        return adapter == IntPtr.Zero ? null : GetGuid(adapter, First + 4); // get_NetworkAdapterId
    }

    private static unsafe int GetByte(IntPtr obj, int slot)
    {
        byte v;
        Check(((delegate* unmanaged[Stdcall]<IntPtr, byte*, int>)Slot(obj, slot))(obj, &v));
        return v;
    }
}
