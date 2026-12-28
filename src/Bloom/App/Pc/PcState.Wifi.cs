using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Native;

namespace Bloom.App;

/// The Wi-Fi: what it is on, the networks in reach, and joining one of them.
internal sealed partial class PcState
{
    /// How well the network is received is not announced.
    private const int WifiMs = 10_000;
    /// Between two looks for networks, which take some four seconds each.
    private const int ScanMs = 20_000;

    private PcWifi? wifiNow;
    private IReadOnlyList<WifiNetwork>? networks;
    private WifiNoList? noNetworks;
    private bool scanning;
    private PcJoin? joining;
    private WifiAttempt? attempt;

    public PcWifi? Wifi => wifiNow;
    public RadioStands WifiStands => wifiNow?.Stands ?? RadioStands.Unknown;

    /// All in reach, the connected one first, then the strongest. Null: not read yet, or NoNetworks says why there is no
    /// list.
    public IReadOnlyList<WifiNetwork>? Networks => networks;
    public WifiNoList? NoNetworks => noNetworks;

    /// The adapter listens for networks.
    public bool Scanning => scanning;

    /// The network that is being joined, or was not.
    public PcJoin? Joining => joining;

    /// The network the PC is on, as the list has it; null while the list does not.
    public WifiNetwork? ConnectedNetwork => networks?.FirstOrDefault(n => n.Connected && n.Name == wifiNow?.Network);

    /// Those to choose from: that have a name and are not the connected one. The one that is being joined keeps its place
    /// when a reading has it not, and so does `kept`, one that is open for its password.
    public IReadOnlyList<WifiNetwork> OtherNetworks(WifiNetwork? kept = null)
    {
        var others = networks?.Where(n => !n.Connected && n.Name.Length > 0).ToList() ?? [];
        if ((joining?.Network ?? kept) is { } mine && !others.Exists(n => n.Is(mine)) && networks?.Any(n => n.Is(mine) && n.Connected) != true)
        {
            int weaker = others.FindIndex(n => n.Signal < mine.Signal);
            others.Insert(weaker < 0 ? others.Count : weaker, mine);
        }
        return others;
    }

    public void SetWifi(bool on)
    {
        if (wifiNow is { } now) Put(ref wifiNow, now with { Radio = on ? RadioState.On : RadioState.Off });
        Ask(wifi, () => Unless(pc.SetRadio(SystemControl.Wifi, on).GetAwaiter().GetResult()), ReadWifiAgain);
    }

    /// Looks for networks now.
    public void Scan()
    {
        if (!holds.ContainsKey(PcWant.Networks)) return;
        Put(ref scanning, true);
        Again(PcWant.Networks, ScanNow);
    }

    /// Whether joining it takes a password: it has one that Windows has not stored, or what it has stored did not do.
    public bool WantsPassword(WifiNetwork network) => WifiProfile.NeedsPassword(network.Security) && (network.Profile is null || IsRefused(network));

    private bool IsRefused(WifiNetwork network) => joining is { Refused: true } join && join.Network.Is(network);

    /// Leaves the present network and joins another, which takes seconds: Joining follows it and a message ends it.
    /// `password`: where WantsPassword; "" for a stored network tries once more with what is stored. `automatic`: Windows
    /// joins a network stored now by itself from then on. One that only Windows can join opens its settings.
    public void Join(WifiNetwork network, string password = "", bool automatic = true)
    {
        if (joining is { Step: PcJoinStep.Connecting } now && now.Network.Is(network)) return;
        if (network.NeedsWindows)
        {
            OpenSettings(WindowsPage.Wifi);
            return;
        }
        if (wifiNow?.Adapter is not { } adapter) return;
        bool refused = IsRefused(network);
        string? typed = WantsPassword(network) && (network.Profile is null || password.Length > 0) ? password : null;
        attempt?.CallOff();
        attempt = null;
        if (typed is not null && !WifiProfile.Accepts(network.Security, typed))
        {
            Put(ref joining, new PcJoin(network, PcJoinStep.BadPassword, refused));
            return;
        }
        var mine = attempt = new WifiAttempt();
        Put(ref joining, new PcJoin(network, PcJoinStep.Connecting, refused));
        Apart(() => pc.JoinWifi(mine, adapter.Id, network, typed, automatic), WifiJoinEnd.Failed, end => Joined(mine, end));
    }

    /// Stops joining, or puts away what came of it.
    public void CancelJoin()
    {
        attempt?.CallOff();
        attempt = null;
        Put(ref joining, null);
    }

    private void Joined(WifiAttempt mine, WifiJoinEnd end)
    {
        ReadWifiAgain();
        // one that was called off can end after the same network is being joined again
        if (attempt != mine || joining is not { } join) return;
        attempt = null;
        if (end is WifiJoinEnd.Joined or WifiJoinEnd.NotStored)
        {
            Put(ref joining, null);
            if (end == WifiJoinEnd.Joined) Say(PcMessageKind.Joined, Tr("연결됨", "Connected"), join.Network.Name);
            else Say(PcMessageKind.JoinedOnce, Tr("연결했지만 비밀번호를 저장하지 못했습니다", "Connected, but couldn't save the password"), join.Network.Name);
            return;
        }
        var ended = join with { Step = end == WifiJoinEnd.WrongPassword ? PcJoinStep.WrongPassword : PcJoinStep.Failed, Refused = true };
        Put(ref joining, ended);
        Say(PcMessageKind.NotJoined, ended.Words, join.Network.Name);
    }

    /// Disconnects the network the PC is on. Windows does not go back to it by itself then.
    public void LeaveNetwork()
    {
        if (wifiNow is { Network: not null, Adapter: { } shown }) OnNetwork(shown, () => pc.LeaveWifi(shown.Id));
    }

    /// Deletes what Windows has stored of a network, its password too, and leaves it where the PC is on it.
    public void ForgetNetwork(WifiNetwork network)
    {
        if (network.Profile is not { } profile || wifiNow?.Adapter is not { } shown) return;
        if (network.Connected) OnNetwork(shown, () => pc.ForgetWifi(shown.Id, profile));
        else Ask(wifi, () => Unless(pc.ForgetWifi(shown.Id, profile)), ReadWifiAgain);
    }

    /// Windows may have changed the network since the user saw it.
    private void OnNetwork(WifiAdapter shown, Func<bool> act) => Ask(wifi, () =>
        pc.WifiAdapters().Exists(a => a.IsStill(shown)) ? Unless(act()) : Tr("이미 연결이 끊긴 네트워크입니다", "This network is no longer connected"), ReadWifiAgain);

    private void ReadWifiAgain()
    {
        Again(PcWant.Wifi, ReadWifi);
        Again(PcWant.Networks, ReadNetworks);
    }

    // ── the worker's ────────────────────────────────────────────────────────────────────────────
    private void BeginWifi(PcHold hold)
    {
        hold.Keep(() => pc.WatchRadio(SystemControl.Wifi, () => Again(hold, ReadWifi)));
        hold.Keep(() => pc.WatchWifi(news => Again(hold, news == WifiNews.Networks ? NetworksChanged : LinkChanged)));
        ReadWifi(hold);
        wifi.Every(hold, ReadWifi, WifiMs);
    }

    private void ReadWifi(PcHold hold)
    {
        var now = new PcWifi(Try(() => pc.RadioStands(SystemControl.Wifi), RadioState.Missing), Native.Wifi.Shown(pc.WifiAdapters()));
        Tell(hold, () => Put(ref wifiNow, now));
    }

    private void LinkChanged(PcHold hold)
    {
        ReadWifi(hold);
        NetworksChanged(hold);
    }

    private void NetworksChanged(PcHold hold)
    {
        if (begun.TryGetValue(PcWant.Networks, out var list)) ReadNetworks(list);
    }

    private void BeginNetworks(PcHold hold)
    {
        ReadNetworks(hold);
        ScanNow(hold);
        wifi.Every(hold, ScanNow, ScanMs);
    }

    private void ReadNetworks(PcHold hold)
    {
        var (list, why) = Native.Wifi.Shown(pc.WifiAdapters()) is { } adapter ? pc.WifiNetworks(adapter.Id) : ([], default);
        Tell(hold, () =>
        {
            Put(ref networks, list);
            Put(ref noNetworks, list is null ? why : null);
            Put(ref scanning, false);
        });
    }

    private void ScanNow(PcHold hold)
    {
        bool listens = Native.Wifi.Shown(pc.WifiAdapters()) is { } adapter && pc.ScanWifi(adapter.Id);
        Tell(hold, () => Put(ref scanning, listens));
    }
}
