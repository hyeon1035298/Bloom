using System;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using static Bloom.Native.WlanClient;

namespace Bloom.Native;

/// How joining a network ended.
internal enum WifiJoinEnd
{
    Joined,
    /// Joined, but the connection could not be stored: the next time it needs its password again.
    NotStored,
    /// The network turned the password down. Windows only suspects this, and a weak signal can look the same.
    WrongPassword,
    /// Windows could not start, or tried and gave up.
    Failed,
    /// The user did not want it any more.
    CalledOff,
}

/// One try to join a network, which the user can call off.
internal sealed unsafe class WifiAttempt
{
    /// Windows is done with a join long before this, and tells so. It ends the wait where that never comes.
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(60);

    /// A late start or save may not overtake the next try. Never held while waiting for the radio.
    private static readonly Lock one = new();

    private readonly BlockingCollection<Event> events = [];
    private volatile bool calledOff;

    public bool IsCalledOff => calledOff;

    /// Stops the wait and leaves the connection unstored. Windows may still join the network.
    public void CallOff()
    {
        calledOff = true;
        events.Add(new Event(Stop, "", 0));
    }

    /// Leaves the present network and joins another. Blocks until it is joined or Windows gives up, which takes seconds.
    ///
    /// With a password, or for an open network that has no stored connection, the connection is stored for every user of the
    /// PC once it has worked, and one that failed leaves nothing behind; `automatic`: Windows joins a network stored now by
    /// itself from then on. Without a password the stored connection is used as it is; with one it is replaced.
    public WifiJoinEnd Run(Guid adapter, WifiNetwork network, string? password, bool automatic)
    {
        bool stored = network.Profile is not null && password is null;
        if (!stored && !WifiProfile.Accepts(network.Security, password ?? "")) return WifiJoinEnd.Failed;
        string profile = network.Profile ?? network.Name;
        try
        {
            using var client = Open();
            if (client is null) return WifiJoinEnd.Failed;
            lock (one)
            {
                if (calledOff) return WifiJoinEnd.CalledOff;
                client.Listen((news, _) =>
                {
                    if (news->Source == SourceAcm && news->Adapter == adapter) events.Add(Read(news));
                });
                Start(client, adapter, network, stored ? profile : WifiProfile.Xml(profile, network.Ssid, network.Security, password ?? "", automatic), stored);
            }
            var end = Ended(profile, events, Longest);
            if (end != WifiJoinEnd.Joined || stored) return end;
            lock (one)
            {
                if (calledOff) return WifiJoinEnd.CalledOff;
                int saved = WlanSaveTemporaryProfile(client.Handle, adapter, profile, IntPtr.Zero, 0, true, IntPtr.Zero);
                if (saved == 0) return end;
                Core.Log.Write($"Wi-Fi: the connection could not be stored ({saved})");
                return WifiJoinEnd.NotStored;
            }
        }
        catch (Exception e) when (Wifi.IsWindows(e))
        {
            Core.Log.Error("Wi-Fi join", e);
            return WifiJoinEnd.Failed;
        }
    }

    private static void Start(WlanClient client, Guid adapter, WifiNetwork network, string description, bool stored)
    {
        const int StoredProfile = 0, TemporaryProfile = 1; // WLAN_CONNECTION_MODE
        byte[] name = Convert.FromHexString(network.Ssid);
        var ssid = new Ssid { Length = (uint)name.Length };
        Marshal.Copy(name, 0, (IntPtr)ssid.Bytes, name.Length);
        fixed (char* text = description)
        {
            var how = new ConnectionParameters { Mode = stored ? StoredProfile : TemporaryProfile, Profile = text, Ssid = &ssid, BssType = Wifi.Infrastructure };
            Check(WlanConnect(client.Handle, adapter, how, IntPtr.Zero));
        }
    }

    internal const int Stop = -1;

    /// `Code`: what Windows told, or Stop. `Profile` and `Reason` (0: it worked) of a connection.
    internal readonly record struct Event(int Code, string Profile, int Reason);

    private static Event Read(Notification* news)
    {
        if (news->Code is not (ConnectionComplete or ConnectionAttemptFail) || news->Data == IntPtr.Zero || news->Size < sizeof(Connection)) return new Event(news->Code, "", 0);
        var connection = (Connection*)news->Data;
        return new Event(news->Code, new string(connection->Profile), connection->Reason);
    }

    /// Waits until Windows is done with joining `profile`. A try that failed is not the end: Windows may try again.
    internal static WifiJoinEnd Ended(string profile, BlockingCollection<Event> events, TimeSpan longest)
    {
        const int PasswordSuspected = 0x48014; // WLAN_REASON_CODE_MSMSEC_PSK_MISMATCH_SUSPECTED
        long until = Environment.TickCount64 + (long)longest.TotalMilliseconds;
        bool started = false, wrongPassword = false;
        while (events.TryTake(out var told, (int)Math.Max(0, until - Environment.TickCount64)))
        {
            if (told.Code == Stop) return WifiJoinEnd.CalledOff;
            if (told.Code == InterfaceRemoval) break;
            if (told.Code == ConnectionStart) started = true;
            // the end of the connection there was before is not this one's
            if (!started || told.Profile != profile) continue;
            if (told is { Code: ConnectionComplete, Reason: 0 }) return WifiJoinEnd.Joined;
            // the end says mostly that the network is not available, and a try before it why
            wrongPassword |= told.Reason == PasswordSuspected;
            if (told.Code == ConnectionComplete) break;
        }
        return wrongPassword ? WifiJoinEnd.WrongPassword : WifiJoinEnd.Failed;
    }
}
