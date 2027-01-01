using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// Colour dots (설정 > 색): click or ←→ picks, Enter goes round; the picked one wears a ring. The `rainbow` one (직접)
/// is a ring of hues round its colour.
internal sealed class Swatches : StackPanel
{
    private readonly List<(string value, SmoothBorder box)> items = new();
    private readonly Dictionary<string, SolidColorBrush> fills = new();
    public string Value { get; private set; }
    public event Action<string>? Picked;

    /// One size's measures: a dot, the box its ring runs round, the room between two boxes, the colour in a rainbow.
    private readonly record struct Measures(double Dot, double Box, double Gap, double Core);

    private static readonly Measures Small = new(18, 26, 2, 8), OnLine = new(22, 34, 7, 10);

    /// From the last dot's ring to its name.
    private const double WordGap = 7;

    private readonly bool onLine;

    /// `onLine`: on a line of the settings: larger dots, the ring in the accent, the rainbow named beside it.
    public Swatches(IEnumerable<(string value, string name, Color color)> options, string value, string? rainbow = null, bool onLine = false)
    {
        this.onLine = onLine;
        var m = !onLine ? Small : OnLine;
        Value = value;
        Orientation = Orientation.Horizontal;
        VerticalAlignment = VerticalAlignment.Center;
        foreach (var (v, name, color) in options)
        {
            var fill = new SolidColorBrush(color);
            fills[v] = fill;
            string vv = v;
            Action choose = () =>
            {
                Set(vv);
                Picked?.Invoke(vv);
            };
            void Pick(object sender, MouseButtonEventArgs e)
            {
                choose();
                e.Handled = true;
            }
            var dot = v == rainbow ? Hues(m.Dot, m.Core, fill) : Disc(m.Dot, fill);
            var ring = new InvokeBorder(choose) { Width = m.Box, Height = m.Box, CornerRadius = new CornerRadius(m.Box / 2), BorderThickness = new Thickness(2), Child = dot, Cursor = Cursors.Hand, ToolTip = name, Margin = new Thickness(m.Gap, 0, 0, 0), Background = Brushes.Transparent };
            ring.MouseLeftButtonUp += Pick;
            items.Add((vv, ring));
            Children.Add(ring);
            if (!onLine || v != rainbow) continue;
            var word = Theme.T(name, 13, Theme.P.TextDim, ellipsis: false);
            word.Margin = new Thickness(WordGap, 0, 0, 0);
            word.Cursor = Cursors.Hand;
            word.MouseLeftButtonUp += Pick;
            Children.Add(word);
        }
        Set(value);
    }

    private static SmoothBorder Disc(double size, Brush fill) => new() { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = fill };

    /// The rainbow's dot: the hues round `fill`.
    private static SmoothBorder Hues(double size, double core, Brush fill)
    {
        var dot = Disc(size, HueRing);
        var inside = Disc(core, fill);
        inside.HorizontalAlignment = HorizontalAlignment.Center;
        inside.VerticalAlignment = VerticalAlignment.Center;
        dot.Child = inside;
        return dot;
    }

    /// A dot's colour, changed in place (직접's while its colour is dragged).
    public void SetColour(string v, Color c)
    {
        if (fills.TryGetValue(v, out var fill)) fill.Color = c;
    }

    /// The hues round a circle, clockwise from red at the top, soft enough to sit among the presets.
    private static readonly ImageBrush HueRing = MakeHueRing();

    private static ImageBrush MakeHueRing()
    {
        const int n = 36;
        var px = new byte[n * n * 4];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                double a = Math.Atan2(x + 0.5 - n / 2.0, n / 2.0 - y - 0.5) * 180 / Math.PI;
                var c = Hsl.To(0xFF, (a + 360) % 360, 0.85, 0.66);
                int i = (y * n + x) * 4;
                (px[i], px[i + 1], px[i + 2], px[i + 3]) = (c.B, c.G, c.R, 0xFF);
            }
        var bmp = System.Windows.Media.Imaging.BitmapSource.Create(n, n, 96, 96, PixelFormats.Bgra32, null, px, n * 4);
        bmp.Freeze();
        var brush = new ImageBrush(bmp);
        brush.Freeze();
        return brush;
    }

    public void Set(string v)
    {
        Value = v;
        var line = onLine ? Theme.P.Mark : Theme.P.Text;
        foreach (var (value, box) in items)
        {
            box.BorderBrush = value == v ? line : Brushes.Transparent;
            AutomationProperties.SetItemStatus(box, value == v ? Tr("선택됨", "Selected") : "");
        }
    }

    public string Step(int delta)
    {
        int i = items.FindIndex(x => x.value == Value);
        Set(items[Math.Clamp(i + delta, 0, items.Count - 1)].value);
        return Value;
    }

    public string Cycle()
    {
        int i = items.FindIndex(x => x.value == Value);
        Set(items[(i + 1) % items.Count].value);
        return Value;
    }
}
