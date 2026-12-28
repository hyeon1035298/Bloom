using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Bloom.App;

namespace Bloom.Ui;

/// Every part with a switch that puts it on the first page or takes it off.
internal sealed class SystemEditView : SystemPageView
{
    /// The list names the part without showing a charge level.
    private const char BatteryOutline = '\uE850';

    private readonly List<Action> reads = [];

    public SystemEditView(SystemContext context, SystemMenus menus) : base(context, menus)
    {
        var list = new StackPanel();
        foreach (var part in PcPart.All) list.Children.Add(RowOf(part));
        Children.Add(SystemPieces.Rows(list));
        Read();
    }

    private SystemRow RowOf(PcPart part)
    {
        var name = new GlyphName();
        name.Show(part == PcPart.Battery ? BatteryOutline : part.Glyph, part.Name);
        var turn = new SwitchKey(on => Pages.Turn(part, on)) { Margin = SwitchKey.Room(SystemLines.EndGap, 0) };
        turn.TakeKeyboard(SwitchKey.Past);
        reads.Add(() => turn.Show(part.Name, SystemPages.Parts.Contains(part)));
        return new SystemRow(SystemLines.LowRow, name, null, turn);
    }

    public override void Read()
    {
        foreach (var read in reads) read();
    }
}
