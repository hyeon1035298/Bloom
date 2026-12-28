using System;
using System.Runtime.InteropServices;
using static Bloom.Native.WlanClient;

namespace Bloom.Native;

/// What Windows announces of the Wi-Fi.
internal enum WifiNews
{
    /// An adapter came or went.
    Adapters,
    /// An adapter began to connect, connected or disconnected.
    Link,
    /// There is another list of networks in reach, or a scan came to nothing.
    Networks,
}

/// Windows' news of the Wi-Fi. How well the connected network is received is not among it: ask again while it is seen.
internal static unsafe class WifiWatch
{
    /// `tell` runs on threads of Windows' and may not wait. Null: Windows' Wi-Fi service does not run, as on a PC without
    /// Wi-Fi.
    public static IDisposable? Open(Action<WifiNews> tell)
    {
        WlanClient? client = null;
        try
        {
            client = WlanClient.Open();
            client?.Listen((news, _) =>
            {
                if (news->Source == SourceAcm && NewsOf(news->Code) is { } known) tell(known);
            });
            return client;
        }
        catch (Exception e) when (Wifi.IsWindows(e))
        {
            Core.Log.Error("Wi-Fi news", e);
            client?.Dispose();
            return null;
        }
    }

    internal static WifiNews? NewsOf(int code) => code switch
    {
        InterfaceArrival or InterfaceRemoval => WifiNews.Adapters,
        ConnectionStart or ConnectionComplete or ConnectionAttemptFail or Disconnected => WifiNews.Link,
        ScanComplete or ScanFail or ScanListRefresh or ProfileChange => WifiNews.Networks,
        _ => null,
    };
}
