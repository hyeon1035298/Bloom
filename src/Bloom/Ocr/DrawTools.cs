using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.Ocr;

/// The bar's second plane, the drawing tools 그리기 opens, the four colours, three sizes, undo and redo.
internal sealed class DrawTools
{
    /// The plane's height: its buttons, the room round them and its edge.
    public const double Tall = BarButton.Low + 2 * (Inset + 1);

    private const double Inset = 4, Dot = 14;

    /// How thick the three sizes are drawn, the pen's and the highlighter's alike.
    private static readonly double[] Lines = { 3, 5, 8 };

    private static string[] ColorNames => new[] { Tr("빨강", "Red"), Tr("노랑", "Yellow"), Tr("파랑", "Blue"), Tr("초록", "Green") }; // the colour picker's names

    private readonly Dictionary<string, BarButton> tools = new();
    private readonly List<BarButton> swatches = new();
    private readonly List<BarButton> sizes = new();
    private readonly BarButton undo, redo;

    public SmoothBorder Plane { get; }

    public DrawTools(DrawLayer layer)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        BarButton Add(FrameworkElement icon, string tip, System.Action click)
        {
            var b = BarButton.Plain(icon, tip, click);
            b.Margin = new Thickness(0.25, 0, 0.25, 0); // keep the tools within the width of the named buttons
            row.Children.Add(b);
            return b;
        }
        BarButton Glyph(char g, string tip, System.Action click) => Add(Theme.Glyph(g, 15, DrawTheme.Tool), tip, click);

        tools["pen"] = Glyph(G.Pen, Tr("펜 (P)", "Pen (P)"), () => layer.Use("pen"));
        tools["mark"] = Glyph(G.Highlight, Tr("형광펜 (H)", "Highlighter (H)"), () => layer.Use("mark"));
        // Shapes in the glyphs' size and weight.
        tools["line"] = Add(new Line { X1 = 2, Y1 = 13, X2 = 13, Y2 = 2, StrokeThickness = 1.4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Width = 15, Height = 15 },
            Tr("직선 (L), Shift로 45° 단위", "Line (L), Shift for 45° steps"), () => layer.Use("line"));
        tools["rect"] = Add(new Rectangle { Width = 14, Height = 11, StrokeThickness = 1.4, RadiusX = 2, RadiusY = 2 },
            Tr("사각형 (R), Shift로 정사각형", "Rectangle (R), Shift for a square"), () => layer.Use("rect"));
        tools["arrow"] = Add(new Polyline
        {
            Points = new PointCollection { new(2, 13), new(13, 2), new(5, 2), new(13, 2), new(13, 10) },
            StrokeThickness = 1.4,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Width = 15,
            Height = 15,
        }, Tr("화살표 (A), Shift로 45° 단위", "Arrow (A), Shift for 45° steps"), () => layer.Use("arrow"));
        tools["mosaic"] = Add(new Path
        {
            Width = 15,
            Height = 15,
            Data = Geometry.Parse("M0,0 H4 V4 H0 Z M5.5,0 H9.5 V4 H5.5 Z M0,5.5 H4 V9.5 H0 Z M11,5.5 H15 V9.5 H11 Z M5.5,11 H9.5 V15 H5.5 Z M11,11 H15 V15 H11 Z"),
        }, Tr("모자이크 (M), 가릴 곳을 드래그", "Mosaic (M), drag over what to hide"), () => layer.Use("mosaic"));
        tools["number"] = Add(new Path
        {
            Width = 16,
            Height = 16,
            Data = Geometry.Parse("M8,0.5 A7.5,7.5 0 1 0 8,15.5 A7.5,7.5 0 1 0 8,0.5 Z M8,1.9 A6.1,6.1 0 1 0 8,14.1 A6.1,6.1 0 1 0 8,1.9 Z M5.8,5.9 L8,4.1 H9 V11.9 H7.5 V6.2 L6.6,7 Z"),
        }, Tr("번호 (N), 누를 때마다 다음 번호", "Number (N), each click adds the next"), () => layer.Use("number"));
        tools["erase"] = Glyph(G.Erase, Tr("지우개 (E), 그은 선을 통째로 지웁니다", "Eraser (E), erases entire strokes"), () => layer.Use("erase"));
        row.Children.Add(BarButton.Rule(20));
        for (int i = 0; i < DrawLayer.Inks.Length; i++)
        {
            int c = i;
            var dot = new Ellipse { Width = Dot, Height = Dot, Fill = DrawTheme.Brush(DrawLayer.Inks[c]) };
            swatches.Add(Add(dot, $"{ColorNames[c]} ({c + 1})", () => layer.Pick(c, null)));
        }
        row.Children.Add(BarButton.Rule(20));
        for (int i = 0; i < Lines.Length; i++)
        {
            int z = i;
            var line = new SmoothBorder { Width = 16, Height = Lines[z], CornerRadius = new CornerRadius(4) };
            sizes.Add(Add(line, new[] { Tr("가는 선", "Thin"), Tr("보통 선", "Medium line"), Tr("굵은 선", "Thick") }[z], () => layer.Pick(null, z)));
        }
        row.Children.Add(BarButton.Rule(20));
        undo = Glyph(G.Undo, Tr("되돌리기 (Ctrl+Z)", "Undo (Ctrl+Z)"), layer.Undo);
        redo = Glyph(G.Redo, Tr("다시 하기 (Ctrl+Y)", "Redo (Ctrl+Y)"), layer.Redo);
        Plane = BarButton.Plane(row, Inset);
        Plane.Height = Tall;
    }

    /// What is in hand: the tool (or the eraser), and the colour and size of the tool that draws.
    public void Show(string tool, int color, int size)
    {
        foreach (var (key, button) in tools) button.Choose(key == tool, DrawTheme.Chosen, DrawTheme.Bright);
        bool ink = tool != "mosaic";
        for (int i = 0; i < swatches.Count; i++)
        {
            swatches[i].IsHitTestVisible = ink;
            swatches[i].Opacity = ink ? 1 : 0.5;
            swatches[i].Choose(ink && i == color, DrawTheme.Chosen, DrawTheme.Bright);
        }
        for (int i = 0; i < sizes.Count; i++)
        {
            sizes[i].Can(ink);
            if (ink) sizes[i].Choose(i == size, DrawTheme.Chosen, DrawTheme.Bright);
        }
    }

    /// Whether there is a step to take back and one to do again.
    public void Can(bool back, bool again)
    {
        undo.Can(back);
        redo.Can(again);
    }
}
