using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Bloom.App;
using Bloom.Native;

namespace Bloom.Ui;

/// A device in reach that is not paired: its name and the button that pairs it. It opens to what the device asks while
/// that goes on.
internal sealed class SystemDevice : SystemOpened
{
    private readonly SystemPages pages;
    private readonly PcState pc;
    private readonly GlyphName name = new();
    private readonly InvokeBorder pair;
    private readonly WorkRing working = SystemPieces.Ring();
    private BluetoothDevice device;
    private PcPairing? shown;

    public SystemDevice(BluetoothDevice device, SystemContext context)
    {
        (this.device, pages, pc) = (device, context.Pages, context.Pc);
        pair = SystemPieces.Button(Tr("연결", "Connect"), () => pages.Pair(this.device));
        pair.Margin = working.Margin = new Thickness(SystemLines.EndGap, 0, 0, 0);
        AutomationProperties.SetAutomationId(pair, SystemPages.Spot(device));
        Head = new SystemRow(SystemLines.ButtonRow, name, null, pair, working);
    }

    public void Show(BluetoothDevice now)
    {
        device = now;
        name.Show(PcGlyphs.Of(now), now.Name);
        AutomationProperties.SetName(pair, $"{now.Name}, {Tr("연결", "Connect")}");
        pair.IsEnabled = pc.Pairing is null or { Step: PcPairStep.Failed }; // one at a time
        var pairing = pc.Pairing is { } its && its.Device.Is(now) ? its : null;
        pair.Visibility = pairing is null ? Visibility.Visible : Visibility.Collapsed;
        working.Visibility = pairing is { Step: PcPairStep.Working } ? Visibility.Visible : Visibility.Collapsed;
        if (pairing == shown) return;
        shown = pairing;
        Body = pairing is null ? null : new SystemPairing(pairing, pages);
    }
}
