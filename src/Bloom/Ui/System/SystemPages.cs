using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.App;
using Bloom.Core;
using Bloom.Native;

namespace Bloom.Ui;

/// What the system window shows and does, whatever it looks like: its page, the network that is open on it, what the pages
/// want of the PC, and where the keyboard goes. The window draws itself anew at each Changed.
internal sealed class SystemPages(PcState pc)
{
    /// Places of the keyboard: these are on a page once, a row's place is by what it is of (Spot). Again and Cancel: the
    /// buttons of what did not work, or waits.
    public const string Back = "back", Pen = "pen", Field = "field", OnNetwork = "network", Again = "again", Cancel = "cancel";

    public static string Spot(PcPart part) => "part." + part.Key;

    public static string Spot(WifiNetwork network) => $"network.{network.Ssid}.{network.Security}";

    public static string Spot(BluetoothDevice device) => "device." + device.Id;

    private bool shown;
    private IDisposable? wish;
    private PcWant[] wanted = [];
    private WifiNetwork? waits; // open, and not being joined yet
    private BluetoothDevice? pairs; // the device that was asked for last
    private string? focus;

    public SystemPage Page { get; private set; }

    /// Windows joins the open network by itself from now on.
    public bool Automatic { get; set; } = true;

    /// The microphone is opened, to see how loud it is.
    public bool Listens { get; private set; }

    /// The network whose fields are open: it waits for its password, is being joined, or was not.
    public WifiNetwork? Open => Page == SystemPage.Wifi ? pc.Joining?.Network ?? waits : null;

    public event Action? Changed;

    /// Words to say once.
    public event Action<string>? Says;

    /// The parts on the first page, in their order.
    public static List<PcPart> Parts => PcPart.Shown(Settings.Current.SystemParts);

    /// Where the keyboard goes now; null: it stays. `isThere`: whether the page as it is drawn has a place, which can come
    /// with the next reading of the PC. `lost`: what had the keyboard is gone.
    public string? TakeFocus(Predicate<string> isThere, bool lost)
    {
        if (focus is { } to && isThere(to))
        {
            focus = null;
            return to;
        }
        return lost ? Array.Find([Again, Cancel, Back], isThere) : null;
    }

    // ── coming and going ────────────────────────────────────────────────────────────────────────
    /// The window comes up, or is asked for another page while it is.
    public void Show(SystemPage page = SystemPage.Parts)
    {
        if (!shown)
        {
            shown = true;
            pc.Changed += Tell;
            pc.Said += Hear;
        }
        if (page != Page) Go(page);
        else KeepUp();
    }

    public void Hide()
    {
        if (!shown) return;
        Leave();
        Page = SystemPage.Parts;
        shown = false;
        pc.Changed -= Tell;
        pc.Said -= Hear;
        KeepUp();
        focus = null;
    }

    public void Go(SystemPage page)
    {
        var from = Page;
        Leave();
        Page = page;
        KeepUp();
        // back to what led there
        focus = page != SystemPage.Parts ? Back : from switch
        {
            SystemPage.Wifi => Spot(PcPart.Wifi),
            SystemPage.Bluetooth => Spot(PcPart.Bluetooth),
            SystemPage.Sound => Spot(PcPart.Output),
            SystemPage.Edit => Pen,
            _ => null,
        };
        Tell();
    }

    /// A join under way goes on without the page. A device that is being paired would wait for an answer nobody sees.
    private void Leave()
    {
        waits = null;
        Listens = false;
        if (pc.Joining is { Step: not PcJoinStep.Connecting }) pc.CancelJoin();
        if (pc.Pairing is not null) pc.CancelPairing();
    }

    /// Closes what is open, else goes back to the first page. False: there is nothing left but to close the window.
    public bool Escape()
    {
        if (Open is { } network)
        {
            waits = null;
            pc.CancelJoin();
            focus = Spot(network);
        }
        else if (pc.Pairing is { } pairing)
        {
            pc.CancelPairing();
            focus = Spot(pairing.Device);
        }
        else if (Page != SystemPage.Parts)
        {
            Go(SystemPage.Parts);
            return true;
        }
        else return false;
        Tell();
        return true;
    }

    private void KeepUp()
    {
        PcWant[] now = !shown ? [] : Page switch
        {
            SystemPage.Parts => [.. Parts.SelectMany(p => p.Wants).Append(PcWant.Power).Distinct()], // Power: the menu under the page
            SystemPage.Wifi => [PcWant.Networks],
            SystemPage.Bluetooth => [PcWant.Search],
            SystemPage.Sound => [PcWant.Mixer, Listens ? PcWant.Listen : PcWant.Level],
            _ => [],
        };
        if (now.SequenceEqual(wanted)) return;
        var before = wish;
        wish = now.Length > 0 ? pc.Want(now) : null;
        before?.Dispose();
        wanted = now;
    }

    private void Tell() => Changed?.Invoke();

    private void Hear(PcMessage message)
    {
        switch (message.Kind)
        {
            case PcMessageKind.Joined or PcMessageKind.JoinedOnce:
                waits = null;
                focus = OnNetwork;
                if (message.Kind == PcMessageKind.JoinedOnce) Says?.Invoke(message.Words);
                break;
            case PcMessageKind.NotJoined when pc.Joining is { } join && pc.WantsPassword(join.Network):
                focus = Field;
                break;
            case PcMessageKind.Question when pc.Pairing is { Step: PcPairStep.EnterPin }:
                focus = Field;
                break;
            case PcMessageKind.Paired when pairs is { } device:
                focus = Spot(device);
                break;
            case PcMessageKind.NotPaired:
                focus = Again;
                break;
            case PcMessageKind.NotChanged:
                Says?.Invoke(message.Words);
                return;
        }
        Tell();
    }

    // ── what is done on the pages ───────────────────────────────────────────────────────────────
    /// A part of the first page comes or goes.
    public void Turn(PcPart part, bool on)
    {
        Settings.Current.SystemParts = part.Turned(Settings.Current.SystemParts, on);
        Settings.Save();
        Tell();
    }

    /// The radio of the page.
    public RadioStands Stands => Page switch
    {
        SystemPage.Wifi => pc.WifiStands,
        SystemPage.Bluetooth => pc.BluetoothStands,
        _ => RadioStands.Missing,
    };

    public void SetRadio(bool on)
    {
        if (Page == SystemPage.Wifi) pc.SetWifi(on);
        if (Page != SystemPage.Bluetooth) return;
        pc.SetBluetooth(on);
        if (on) pc.Search();
    }

    /// Looks again for what the page lists.
    public void Refresh()
    {
        if (Page == SystemPage.Wifi) pc.Scan();
        if (Page == SystemPage.Bluetooth) pc.Search();
    }

    /// A press on a network's row: one that Windows knows, or that is open to all, is joined at once.
    public void Press(WifiNetwork network)
    {
        if (Open?.Is(network) == true) return;
        pc.CancelJoin();
        Automatic = true;
        focus = null;
        if (pc.WantsPassword(network))
        {
            waits = network;
            focus = Field;
        }
        else pc.Join(network);
        Tell();
    }

    /// Pairs a device that was found, or tries it once more.
    public void Pair(BluetoothDevice device)
    {
        pairs = device;
        focus = null;
        pc.Pair(device);
        Tell();
    }

    /// Enter in the field, or the button beside it. While a network is being joined, or a device works, it is meant for
    /// what was there before.
    public void Enter(string typed)
    {
        if (Open is { } network)
        {
            pc.Join(network, typed, Automatic);
            if (pc.Joining is { Step: PcJoinStep.BadPassword }) focus = Field;
            Tell();
        }
        else if (pc.Pairing is { Step: PcPairStep.SameNumber or PcPairStep.EnterPin }) pc.Answer(true, typed);
    }

    public void Listen(bool on)
    {
        Listens = on && Page == SystemPage.Sound;
        KeepUp();
        Tell();
    }
}
