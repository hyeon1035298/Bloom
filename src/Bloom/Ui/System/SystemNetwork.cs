using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Bloom.App;
using Bloom.Native;
using Bloom.Search;

namespace Bloom.Ui;

/// A network in reach: a row that opens to ask for its password and to say how joining it goes.
internal sealed class SystemNetwork : SystemOpened
{
    private const double LockSize = 12;

    private readonly SystemContext context;
    private readonly GlyphName name = new();
    private readonly TextBlock locked = Theme.Glyph(G.Lock, LockSize, Theme.P.TextFaint);
    private readonly SystemRow row;
    private WifiNetwork network;
    private SystemJoin? join;

    public SystemNetwork(WifiNetwork network, SystemContext context)
    {
        (this.network, this.context) = (network, context);
        locked.Margin = new Thickness(SystemLines.EndGap, 0, 0, 0);
        row = new SystemRow(SystemLines.LowRow, name, () => context.Pages.Press(this.network), locked);
        AutomationProperties.SetAutomationId(row, SystemPages.Spot(network));
        Head = row;
    }

    /// Whether joining it takes more than a press by someone who has never been on it.
    public static bool Secured(WifiNetwork network) => network.Security is not (WifiSecurity.Open or WifiSecurity.EnhancedOpen);

    public static string SecuredWords => Tr("보안", "Secured");

    public void Show(WifiNetwork now)
    {
        network = now;
        name.Show(PcGlyphs.Of(now), now.Name);
        locked.Visibility = Secured(now) ? Visibility.Visible : Visibility.Collapsed;
        List<string> said = [now.Name];
        if (Secured(now)) said.Add(SecuredWords);
        if (now.Profile is not null) said.Add(Tr("저장됨", "Saved"));
        AutomationProperties.SetName(row, string.Join(", ", said));

        bool open = context.Pages.Open?.Is(now) == true, asks = context.Pc.WantsPassword(now);
        if (open != join is not null || join is not null && join.Asks != asks)
        {
            join = open ? new SystemJoin(context.Pages, asks) : null;
            Body = join;
        }
        join?.Show(context.Pc.Joining is { } joining && joining.Network.Is(now) ? joining : null);
    }
}
