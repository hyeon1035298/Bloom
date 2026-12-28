using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Bloom.Board.Core;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// What a card is at a glance, small: its picture, its colours, its note's tint or its kind's icon. It stands before a
/// card's name in the outline, on a message that names a card and beside what goes along to the AI.
internal static class BoardCardMark
{
    public const double Width = 22, Height = 20;

    /// The widest decode a mark asks for.
    private const int PictureWidth = 64;

    private const char FrameGlyph = '\uE8A9';

    /// `pictures`: where an image card's picture comes from, now or when it has been read; without it the card shows its
    /// icon. `width`, `height`, `radius`: the picture's room.
    public static Border Of(BoardOutlineLine line, string boardDir, IBoardImageProvider? pictures, double width = Width, double height = Height, double radius = 4)
    {
        var mark = new Border { Width = width, Height = height, VerticalAlignment = VerticalAlignment.Center };
        if (line.Picture is not { } file || pictures is null)
        {
            mark.Child = Drawn(line);
            return mark;
        }
        void Fill()
        {
            if (pictures.GetImage(boardDir, file.Hash, file.Extension, PictureWidth, Fill) is not { } image) return;
            var brush = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
            brush.Freeze();
            mark.Child = new SmoothBorder { CornerRadius = new CornerRadius(radius), Background = brush };
        }
        mark.Child = Theme.Glyph(G.Camera, 13, Theme.P.TextDim);
        Fill();
        return mark;
    }

    private static FrameworkElement Drawn(BoardOutlineLine line)
    {
        switch (line)
        {
            case { Kind: BoardOutlineKind.Task, Tint: { } state }:
                return Dot(state, 8);
            case { Kind: BoardOutlineKind.Frame, Tint: { } tag }:
                return Dot(tag, 9);
            case { Tint: { } note }:
                return Note(note);
            case { Colours.Length: > 0 }:
                return Wheel(line.Colours.Split(' '));
            case { Kind: BoardOutlineKind.Frame }:
                return Theme.Glyph(FrameGlyph, 14, Theme.P.TextDim);
            case { Kind: BoardOutlineKind.Overview }:
                return Theme.Glyph(G.Document, 14, Theme.P.TextDim);
        }
        return Theme.Glyph(line.CardKind is { } kind ? BoardCardGlyph.Of(kind) : G.Document, 14, Theme.P.TextDim);
    }

    private static Ellipse Dot(Color colour, double size) => new()
    {
        Width = size,
        Height = size,
        Fill = BoardPanelKit.Frozen(colour),
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    /// A sticky note in its colour, its lower right corner folded.
    private static SmoothBorder Note(Color tint) => new()
    {
        Width = 17,
        Height = 16,
        CornerRadius = new CornerRadius(3, 3, 7, 3),
        Background = BoardPanelKit.Frozen(tint),
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    /// A colour card's colours as a wheel.
    private static Path Wheel(string[] hexes)
    {
        const double R = 8;
        const int Most = 6;
        string[] shown = [.. hexes.Take(Most)];
        var group = new DrawingGroup();
        if (shown.Length == 1) group.Children.Add(new GeometryDrawing(BoardInks.Brush(shown[0]), null, new EllipseGeometry(new Point(R, R), R, R)));
        else
        {
            double step = 2 * Math.PI / shown.Length;
            Point At(double angle) => new(R + (R * Math.Sin(angle)), R - (R * Math.Cos(angle)));
            for (int i = 0; i < shown.Length; i++)
            {
                var piece = new PathFigure(new Point(R, R), [new LineSegment(At(i * step), false), new ArcSegment(At((i + 1) * step), new Size(R, R), 0, step > Math.PI, SweepDirection.Clockwise, false)], true);
                group.Children.Add(new GeometryDrawing(BoardInks.Brush(shown[i]), null, new PathGeometry([piece])));
            }
        }
        group.Freeze();
        return new Path
        {
            Width = R * 2,
            Height = R * 2,
            Data = new EllipseGeometry(new Point(R, R), R, R),
            Fill = new DrawingBrush(group) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top },
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
    }
}
