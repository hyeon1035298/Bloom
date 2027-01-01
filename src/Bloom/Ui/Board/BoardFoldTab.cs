using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// What is left of the folded side: a tab grown out of the board's left edge, half way down. A press brings the side
/// back.
internal sealed class BoardFoldTab : Grid, IStyled
{
    /// How far it reaches over the board.
    public const double TabWidth = 34;

    internal const char ListGlyph = '\uE8A9';

    private const double TabHeight = 108, Corner = 17, Join = 16;

    private readonly Path shape;
    private readonly Path rim;
    private readonly TextBlock glyph = Theme.Glyph(ListGlyph, 16, Theme.P.Text), chevron = Theme.Glyph(G.Right, 9, Theme.P.TextDim);

    public BoardFoldTab(Action open)
    {
        Width = TabWidth;
        Height = TabHeight + (Join * 2);
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Center;

        shape = new Path { Data = Outline(closed: true) };
        rim = new Path { Data = Outline(closed: false), StrokeThickness = 1, IsHitTestVisible = false };
        Restyle();

        var marks = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        marks.Children.Add(glyph);
        chevron.Margin = new Thickness(0, 12, 0, 0);
        marks.Children.Add(chevron);
        var face = new InvokeBorder(open)
        {
            Height = TabHeight,
            CornerRadius = new CornerRadius(0, Corner, Corner, 0),
            Background = Brushes.Transparent,
            ToolTip = Tr("보드 목록과 목차", "Boards and outline"),
            Child = marks,
        };
        AutomationProperties.SetName(face, Tr("보드 목록과 목차", "Boards and outline"));
        ButtonPress.On(face, over => shape.Fill = over ? Theme.P.Btn : Rest);
        face.TakePointer();
        face.TakeKeyboard();
        Children.Add(shape);
        Children.Add(rim);
        Children.Add(face);
    }

    private static Brush Rest => Theme.P.Menu;

    public void Restyle()
    {
        shape.Fill = Rest;
        rim.Stroke = Theme.P.CardLine;
        glyph.Foreground = Theme.P.Text;
        chevron.Foreground = Theme.P.TextDim;
        Margin = new Thickness(BoardWindowLayout.Air, BoardHeaderBar.BarHeight, 0, BoardWindowLayout.Air);
    }

    /// The tab with the two hollow joins that lead it into the edge.
    private static StreamGeometry Outline(bool closed)
    {
        const double Top = Join, Bottom = Join + TabHeight, Side = TabWidth - Corner;
        var join = new Size(Join, Join);
        var corner = new Size(Corner, Corner);
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(new Point(0, 0), closed, closed);
            g.ArcTo(new Point(Join, Top), join, 0, false, SweepDirection.Counterclockwise, true, true);
            g.LineTo(new Point(Side, Top), true, true);
            g.ArcTo(new Point(TabWidth, Top + Corner), corner, 0, false, SweepDirection.Clockwise, true, true);
            g.LineTo(new Point(TabWidth, Bottom - Corner), true, true);
            g.ArcTo(new Point(Side, Bottom), corner, 0, false, SweepDirection.Clockwise, true, true);
            g.LineTo(new Point(Join, Bottom), true, true);
            g.ArcTo(new Point(0, Bottom + Join), join, 0, false, SweepDirection.Counterclockwise, true, true);
        }
        geometry.Freeze();
        return geometry;
    }
}
