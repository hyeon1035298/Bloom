using System.Collections.Generic;
using System.Windows.Controls;
using Bloom.App;
using Bloom.Native;

namespace Bloom.Ui;

/// The Bluetooth's page: the paired devices, then those that wait to be.
internal sealed class SystemBluetoothView : SystemPageView
{
    private readonly TextBlock off = SystemPieces.Words(), nonePaired = SystemPieces.Words(), noneFound = SystemPieces.Words();
    private readonly SmoothBorder offRegion;
    private readonly StackPanel searching = SystemPieces.Searching(), lists = new();
    private readonly KeptRows<BluetoothDevice, SystemPairedDevice> paired;
    private readonly KeptRows<BluetoothDevice, SystemDevice> found;

    public SystemBluetoothView(SystemContext context, SystemMenus menus) : base(context, menus)
    {
        StackPanel mine = new(), others = new();
        paired = new(mine, device => SystemPages.Spot(device), device => new SystemPairedDevice(device, menus), (row, device) => row.Show(device));
        found = new(others, device => SystemPages.Spot(device), device => new SystemDevice(device, context), (row, device) => row.Show(device));
        lists.Children.Add(SystemPieces.Caption(Tr("등록된 기기", "Paired devices"), first: true));
        lists.Children.Add(SystemPieces.Rows(new StackPanel { Children = { mine, nonePaired } }));
        lists.Children.Add(SystemPieces.Caption(Tr("새 기기", "New devices"), searching));
        lists.Children.Add(SystemPieces.Rows(new StackPanel { Children = { others, noneFound } }));
        Children.Add(offRegion = SystemPieces.Rows(off));
        Children.Add(lists);
        Read();
    }

    public override void Read()
    {
        var stands = Pc.BluetoothStands;
        bool works = stands == RadioStands.On;
        SystemPieces.Say(off, stands == RadioStands.Off ? Tr("블루투스가 꺼져 있습니다", "Bluetooth is off") : stands.Words());
        Show(offRegion, !works);
        Show(lists, works);
        if (!works) return;

        paired.Show(Pc.PairedDevices ?? []);
        Show(nonePaired, paired.Count == 0);
        SystemPieces.Say(nonePaired, Pc.PairedDevices is null ? PcWords.Checking : Tr("등록된 기기가 없습니다", "No paired devices yet"));

        Show(searching, Pc.Searching);
        List<BluetoothDevice> all = [.. Pc.FoundDevices];
        if (Pc.Pairing is { Device: var asked } && !all.Exists(asked.Is)) all.Insert(0, asked); // it stays while it is being paired
        found.Show(all);
        Show(noneFound, found.Count == 0);
        SystemPieces.Say(noneFound, Pc.Searching ? Tr("기기를 연결 대기 상태로 두세요", "Put the device in pairing mode") : Tr("찾은 기기가 없습니다", "No devices found"));
    }
}
