using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Bloom.App;
using Bloom.Search;

namespace Bloom.Ui;

/// The head of a page that was gone to: the way back, the page's name, and the switch of the radio it is of, each over what
/// the rows have there.
internal sealed class SystemHead : DockPanel
{
    private const double Ends = 14, BackSize = 13, NameSize = 15;

    private readonly SystemPages pages;
    private readonly SwitchKey turn;

    public SystemHead(SystemPages pages)
    {
        this.pages = pages;
        Height = SystemLines.Picture;
        Margin = new Thickness(SystemLines.Side, Ends, SystemLines.Side, Ends);
        var back = ButtonLook.OnFrame(new InvokeBorder(() => pages.Go(SystemPage.Parts))
        {
            Child = Theme.Glyph(G.Left, BackSize, Theme.P.TextDim),
            Role = () => Radii.Control(SystemLines.Picture),
            Width = SystemLines.Picture,
            Height = SystemLines.Picture,
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = Tr("뒤로", "Back"),
        });
        AutomationProperties.SetAutomationId(back, SystemPages.Back);
        back.TakePointer();
        back.TakeKeyboard();
        turn = new SwitchKey(pages.SetRadio) { Margin = SwitchKey.Room(SystemLines.EndGap, 0) };
        turn.TakeKeyboard(SwitchKey.Past);
        SetDock(turn, Dock.Right);
        var name = Theme.T(NameOf(pages.Page), NameSize, Theme.P.Text, Theme.Semi);
        name.Margin = new Thickness(SystemLines.PictureGap, 0, 0, 0);
        foreach (var piece in (UIElement[])[back, turn, name]) Children.Add(piece);
        Read();
    }

    private static string NameOf(SystemPage page) => page switch
    {
        SystemPage.Wifi => PcPart.Wifi.Name,
        SystemPage.Bluetooth => PcPart.Bluetooth.Name,
        SystemPage.Sound => PcPart.Output.Name,
        _ => Tr("편집", "Edit"),
    };

    /// The switch as the radio stands now.
    public void Read()
    {
        turn.Visibility = pages.Stands.CanTurn() ? Visibility.Visible : Visibility.Collapsed;
        turn.Show(NameOf(pages.Page), pages.Stands == RadioStands.On);
    }
}
