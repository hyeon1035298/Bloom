using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Bloom.App;
using Bloom.Native;

namespace Bloom.Ui;

/// The Wi-Fi's page: the network the PC is on, then the others in reach.
internal sealed class SystemWifiView : SystemPageView
{
    private readonly TextBlock off = SystemPieces.Words(), none = SystemPieces.Words();
    private readonly SmoothBorder offRegion, listRegion;
    private readonly FrameworkElement onRegion;
    private readonly DockPanel caption;
    private readonly StackPanel searching = SystemPieces.Searching(), noList;
    private readonly SeatedName name = new();
    private readonly SystemRow on;
    private readonly InvokeBorder location;
    private readonly KeptRows<WifiNetwork, SystemNetwork> others;

    public SystemWifiView(SystemContext context, SystemMenus menus) : base(context, menus)
    {
        var leave = SystemPieces.Button(Tr("연결 끊기", "Disconnect"), Pc.LeaveNetwork);
        leave.Margin = new Thickness(SystemLines.EndGap, 0, 0, 0);
        SystemRow row = null!;
        row = on = SystemRow.Alone(name, () => Menus.Network(row), leave);
        AutomationProperties.SetAutomationId(on, SystemPages.OnNetwork);

        location = SystemPieces.Button(Tr("위치 설정 열기", "Open location settings"), () => Context.OpenWindows(WindowsPage.Location));
        (location.HorizontalAlignment, location.Margin) = (HorizontalAlignment.Left, new Thickness(SystemLines.RowIn, 0, SystemLines.RowIn, SystemLines.RowIn));
        noList = new StackPanel { Children = { none, location } };
        var list = new StackPanel();
        others = new(list, network => SystemPages.Spot(network), network => new SystemNetwork(network, context), (at, network) => at.Show(network));

        Children.Add(offRegion = SystemPieces.Rows(off));
        Children.Add(onRegion = SystemPieces.Each([on]));
        Children.Add(caption = SystemPieces.Caption(Tr("다른 네트워크", "Other networks"), searching));
        Children.Add(listRegion = SystemPieces.Rows(new StackPanel { Children = { list, noList } }));
        Read();
    }

    public override void Read()
    {
        var stands = Pc.WifiStands;
        bool works = stands == RadioStands.On;
        SystemPieces.Say(off, stands == RadioStands.Off ? Tr("Wi-Fi가 꺼져 있습니다", "Wi-Fi is off") : stands.Words());
        Show(offRegion, !works);
        var adapter = works && Pc.Wifi?.Adapter is { Link: WifiLink.Connected } connected ? connected : null;
        Show(onRegion, adapter is not null);
        Show(caption, works);
        Show(listRegion, works);
        if (adapter is not null)
        {
            var network = Pc.ConnectedNetwork;
            string title = adapter.Network ?? PcPart.Wifi.Name, words = Tr("연결됨", "Connected");
            if (network is not null && SystemNetwork.Secured(network)) words += $", {SystemNetwork.SecuredWords}";
            name.Show(new PcRow(network is null ? PcPart.Wifi.Glyph : PcGlyphs.Of(network), title, words, Lit: true));
            AutomationProperties.SetName(on, $"{title}, {words}");
        }
        if (!works) return;
        Show(searching, Pc.Scanning);
        others.Show(Pc.OtherNetworks(kept: Pages.Open));
        Show(noList, others.Count == 0);
        Show(location, Pc is { Networks: null, NoNetworks: WifiNoList.Location });
        if (others.Count == 0) SystemPieces.Say(none, WhyNone());
    }

    private string WhyNone()
    {
        if (Pc.Networks is not null) return Pc.Scanning ? SystemPieces.SearchWords : Tr("다른 네트워크가 없습니다", "No other networks");
        return Pc.NoNetworks switch
        {
            WifiNoList.Location => Tr("Windows는 위치 권한이 있는 앱에만 네트워크 목록을 보여 줍니다. 위치 설정에서 위치 서비스와 데스크톱 앱의 위치 접근을 켜세요.", "Windows only shows networks to apps with location access. Turn on location services and desktop app access in location settings."),
            WifiNoList.Failed => Tr("네트워크 목록을 불러오지 못했습니다", "Couldn't load the network list"),
            _ => SystemPieces.SearchWords,
        };
    }
}
