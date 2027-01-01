using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.App;

namespace Bloom.Ui;

/// 시스템's rows, made for the place it has: its levels first, in their order, then what is pressed (SystemPlan).
internal sealed class SystemPanel : Panel
{
    private readonly SystemPlan plan;
    private readonly int levels;

    /// `lines`: how many upright lines each level has; `items`: how many things are pressed; `column`: how wide a low line is.
    public SystemPanel(HomeSpot spot, IReadOnlyList<int> lines, int items, double column)
    {
        plan = new SystemPlan(spot.Inner, spot.Body, lines, items, column);
        levels = lines.Count;
    }

    /// How many of its rows it shows.
    public int Rows => levels + plan.Shown;

    /// What is pressed has a tile, else a row.
    public PartGround Ground => plan.Tiles ? PartGround.Tile : PartGround.Line;

    /// How the levels stand in it.
    public LevelForm Level => plan.Level;

    /// The one that stands as the `i`th of what is pressed.
    public PcTileView Pressed(int i, PcPart part, PcState pc) => new(part, pc, plan.Form, plan.Item(i).Height);

    /// Where row `i` lies, with the plane it gets round its words.
    private Rect Place(int i)
    {
        Rect at;
        if (i < levels)
        {
            var past = LevelPlaces.Past(Level);
            at = plan.Line(i);
            at = new Rect(at.X - past.Left, at.Y - past.Top, at.Width + past.Left + past.Right, at.Height + past.Top + past.Bottom);
        }
        else
        {
            at = plan.Item(i - levels);
            if (!plan.Tiles) at = new Rect(at.X - PcTileView.LineStart, at.Y, at.Width + PcTileView.LineStart + PcTileView.LineEnd, at.Height);
        }
        at.Offset(HomeSpot.Side - HomeSpot.RowSide, 0); // the panel has the room of the rows' planes
        return at;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double wide = 0, high = 0;
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            var at = Place(i);
            InternalChildren[i].Measure(at.Size);
            (wide, high) = (Math.Max(wide, at.Right), Math.Max(high, i < levels ? at.Bottom - LevelPlaces.Past(Level).Bottom : at.Bottom));
        }
        return new Size(wide, high);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        for (int i = 0; i < InternalChildren.Count; i++) InternalChildren[i].Arrange(Place(i));
        return finalSize;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (plan.Rule is { } x) dc.DrawRectangle(Theme.P.Line, null, new Rect(Math.Round(x) + HomeSpot.Side - HomeSpot.RowSide, 0, 1, ActualHeight));
    }
}
