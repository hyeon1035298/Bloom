using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Bloom.App;
using Bloom.Native;

namespace Bloom.Ui;

/// A device that is paired with the PC: whether it is connected, how full its battery is, and its menu.
internal sealed class SystemPairedDevice : Decorator
{
    private readonly SeatedName name = new();
    private readonly Border battery = new() { Margin = new Thickness(SystemLines.EndGap, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private BluetoothDevice device;
    private int? level;

    public SystemPairedDevice(BluetoothDevice device, SystemMenus menus)
    {
        this.device = device;
        var row = new SystemRow(SystemLines.Row, name, () => menus.Device(this.device, this), battery);
        AutomationProperties.SetAutomationId(row, SystemPages.Spot(device));
        Child = row;
    }

    public void Show(BluetoothDevice now)
    {
        device = now;
        string words = now.Connected ? Tr("연결됨", "Connected") : PcWords.NotConnected;
        name.Show(new PcRow(PcGlyphs.Of(now), now.Name, words, now.Connected));
        AutomationProperties.SetName(Child, $"{now.Name}, {words}{(now.Battery is { } full ? $", {full}%" : "")}");
        if (now.Battery == level) return;
        level = now.Battery;
        battery.Child = level is { } percent ? PcBatteryView.CellOf(new PcBattery(now.Name, percent)) : null;
    }
}
