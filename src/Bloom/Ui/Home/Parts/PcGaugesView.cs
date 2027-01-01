using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.App;
using Bloom.Core;

namespace Bloom.Ui;

/// What a part of the PC tells (PcGauge) as a home block: its two numbers beside each other, or a row for each of several
/// drives and batteries.
internal sealed class PcGaugesView : PcView
{
    /// The room between two cells, with a rule in its middle, and what stays free over and under that.
    private const double Apart = 32, RuleEnds = 6;

    /// How wide a plate is for each cell at the least, less what the last one needs no room beside it for.
    private const double CellWide = 140, LastLess = 20;

    /// A cell's heights in the rows under the block's head: the least takes that one's place, and the most has a larger number.
    private const int CellLeast = 1, CellUsual = 2, CellMost = 3, RowsMost = 8;

    private const double NoneSize = TextSize.Row;

    private readonly List<PcGaugeCell> cells = [];
    private readonly TextBlock none = Theme.T("", NoneSize, Theme.P.TextFaint);

    public PcGaugesView(PcPart part, PcState pc) : base(part, pc)
    {
        Children.Add(none);
        Read();
    }

    /// Whether `count` things of the part stand in rows.
    private static bool Listed(PcPart part, int count) => count > 1 && (part == PcPart.Storage || part == PcPart.Battery);

    /// The heights `count` of them have a design for.
    public static HomeSpec Size(PcPart part, int count) => Listed(part, count)
        ? HomeSpec.Between(1, Math.Min(count, RowsMost), Math.Min(count, RowsMost), 208)
        : HomeSpec.Between(CellLeast, CellMost, CellUsual, CellWide * Math.Max(1, count) - LastLess);

    /// The part in its place: without the block's head where that would leave a single line for it, as each cell has its name.
    public static HomeBody In(HomeSpot spot, PcPart part, PcState pc)
    {
        var view = new PcGaugesView(part, pc);
        if (spot.Head == HomeHead.None || spot.Rows > 1 || view.Listed()) return HomeBody.Of(view);
        view.Margin = new Thickness(HomeSpot.Side, HomeGrid.Gap, HomeSpot.Side, HomeGrid.Gap);
        return HomeBody.Filling(view) with { Headless = true };
    }

    protected override void Read()
    {
        var all = PcGauge.Of(Part, Pc);
        // one alone has its name in the line for what there is to say of it, where that is nothing
        if (all is [{ Words: "", Share: not null } one]) all = [one with { Name = "", Words = one.Name }];
        while (cells.Count > all.Count)
        {
            Children.Remove(cells[^1]);
            cells.RemoveAt(cells.Count - 1);
        }
        for (int i = 0; i < all.Count; i++)
            if (i < cells.Count) cells[i].Show(all[i]);
            else
            {
                cells.Add(new PcGaugeCell(all[i]));
                Children.Add(cells[i]);
            }
        none.Text = PcGauge.None(Part, Pc);
        none.Visibility = all.Count == 0 ? Visibility.Visible : Visibility.Hidden;
        InvalidateMeasure();
        InvalidateVisual();
    }

    private bool Listed() => Listed(Part, cells.Count);

    protected override double Own(double width) => (Listed() ? 1 : CellUsual) * HomeGrid.Module;

    private Rect CellAt(int i, Size size)
    {
        if (Listed()) return new Rect(0, i * HomeGrid.Module, size.Width, HomeGrid.Module);
        double wide = Math.Max(0, (size.Width - Apart * (cells.Count - 1)) / cells.Count);
        return new Rect(i * (wide + Apart), 0, wide, size.Height);
    }

    protected override void Lay(Size room)
    {
        OnLine.Fit(none, room.Width);
        double names = Listed() ? cells.Max(cell => cell.NameTo) : 0;
        for (int i = 0; i < cells.Count; i++)
        {
            var at = CellAt(i, room);
            cells[i].NamesTo = names;
            cells[i].Visibility = at.Bottom <= room.Height + 0.5 ? Visibility.Visible : Visibility.Hidden;
            cells[i].Measure(at.Size);
        }
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        OnLine.Start(none, 0, HomeGrid.Module / 2);
        for (int i = 0; i < cells.Count; i++) cells[i].Arrange(CellAt(i, finalSize));
        return finalSize;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (Listed()) return;
        for (int i = 1; i < cells.Count; i++)
            dc.DrawRectangle(Theme.P.Line, null, new Rect(Math.Round(CellAt(i, RenderSize).X - Apart / 2), RuleEnds, 1, Math.Max(0, ActualHeight - 2 * RuleEnds)));
    }
}
