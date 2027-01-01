using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Bloom.App;
using Bloom.Search;

namespace Bloom.Ui;

/// The first page: the parts that are put on it, in groups. The rows that lead to a page of their own come first, then the
/// upright lines and the quick keys, then each part that takes the whole width.
internal sealed class SystemPartsView : SystemPageView
{
    private const double ArrowSize = 12;

    /// The mixer's name over it.
    private const double HeadOver = 12, HeadHigh = 20, HeadGap = 8;

    private readonly List<Action> reads = [];

    public SystemPartsView(SystemContext context, SystemMenus menus) : base(context, menus)
    {
        var parts = SystemPages.Parts;
        List<PcPart> rows = [], controls = [], wide = [];
        foreach (var part in parts)
            (PcRow.Of(part, Pc, home: false) is not null ? rows : part.Shape == PcPartShape.Wide ? wide : controls).Add(part);
        if (rows.Count > 0) Children.Add(SystemPieces.Each(rows.ConvertAll(RowOf), top: true));
        if (controls.Count > 0)
        {
            var both = new SystemControls(context, controls, top: Children.Count == 0);
            reads.Add(both.Read);
            Children.Add(both);
        }
        foreach (var part in PcPart.All.Where(wide.Contains)) Children.Add(SystemPieces.Region(Wide(part), top: Children.Count == 0));
        if (Children.Count == 0)
        {
            var none = SystemPieces.Words();
            SystemPieces.Say(none, Tr("아래 연필 단추로 보일 항목을 고르세요", "Use the pen button below to choose what to show"));
            Children.Add(SystemPieces.Rows(none, top: true));
        }
        Read();
    }

    public override void Read()
    {
        foreach (var read in reads) read();
    }

    private SystemRow RowOf(PcPart part)
    {
        var name = new SeatedName();
        var turn = new SwitchKey(on => PcRow.Turn(part, Pc, on)) { Margin = SwitchKey.Room(SystemLines.EndGap, 0) };
        turn.TakeKeyboard(SwitchKey.Past);
        var arrow = Theme.Glyph(G.Right, ArrowSize, Theme.P.TextFaint);
        arrow.Margin = new Thickness(SystemLines.ArrowGap, 0, 0, 0);
        var page = part == PcPart.Wifi ? SystemPage.Wifi : part == PcPart.Bluetooth ? SystemPage.Bluetooth : SystemPage.Sound;
        var row = SystemRow.Alone(name, () => Pages.Go(page), arrow, turn);
        AutomationProperties.SetAutomationId(row, SystemPages.Spot(part));
        reads.Add(() =>
        {
            var now = PcRow.Of(part, Pc, home: false)!;
            name.Show(now);
            turn.Visibility = now.Switch is null ? Visibility.Collapsed : Visibility.Visible;
            turn.Show(now.Title, now.Switch == true);
            AutomationProperties.SetName(row, $"{now.Title}, {now.Words}");
        });
        return row;
    }

    /// A part that takes the whole width, which follows the PC by itself.
    private FrameworkElement Wide(PcPart part)
    {
        if (part == PcPart.Mixer) return Mixer();
        var view = SystemPieces.Part(PcPartView.Of(part, Pc));
        if (view is PcPowerView power) power.Pressed += ending => Menus.Leave(ending, power);
        return view;
    }

    /// The mixer under its name and that of the device that sounds.
    private StackPanel Mixer()
    {
        var title = Theme.Title(PcPart.Mixer.Name, PcText.Window.Words, Theme.P.TextFaint);
        var device = Theme.T("", PcText.Window.Words, Theme.P.TextDim);
        device.Margin = new Thickness(HeadGap, 0, 0, 0);
        reads.Add(() => device.Text = Pc.DefaultOutput?.Name ?? "");
        var head = new DockPanel { Height = HeadHigh, Margin = new Thickness(SystemLines.In, HeadOver, SystemLines.In, 0), Children = { title, device } };
        return new StackPanel { Children = { head, SystemPieces.Mixer(Pc) } };
    }
}
