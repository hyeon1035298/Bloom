using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The colour view's stage, across the top of the launcher (in place of a preview pane): the row selected shown big. A
/// colour fills it with its name and HEX large on it and a sample of off-white and off-black words with their contrast
/// and grade; a gradient fills it with chips along its lower edge (each stop's HEX and place, the view's own colour
/// marked) and its CSS under it. Over it the row's label and, on the right, the recent colours as swatches to click.
internal sealed class ColorStage : StackPanel
{
    // the sizes of the approved frames: the launcher at 1240 × 796, and the small one (760 × 476)
    private const double BandHeight = 168, SmallBandHeight = 92, GradientHeight = 128, SmallGradientHeight = 60;
    private const double PinHeight = 26, PinOverlap = 13, PinInset = 18, PinGap = 6, CssHeight = 19;
    private const double SwatchSide = 18;

    /// A swatch of the recent ones was clicked.
    public Action<Color>? RecentClicked;

    /// Draws `show` (nothing: the stage is empty) with `recent` over it; `small` for a short launcher.
    public void Show(ColorShow? show, IReadOnlyList<Color> recent, bool small)
    {
        Children.Clear();
        if (show is null || show.Stops.Count == 0) return;
        Children.Add(Head(show.Label, recent));
        Children.Add(show.Gradient ? GradientZone(show, small) : Band(show.Stops[0], small));
    }

    /// The header line: the label as a list header has it, the recent colours at its right end.
    private FrameworkElement Head(string label, IReadOnlyList<Color> recent)
    {
        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        if (recent.Count > 0)
        {
            var words = Theme.T(Tr("최근 색", "Recent Colors"), 11.5, Theme.P.TextFaint, null, false);
            words.VerticalAlignment = VerticalAlignment.Center;
            words.Margin = new Thickness(0, 0, 4, 0);
            right.Children.Add(words);
            foreach (var c in recent) right.Children.Add(RecentSwatch(c));
        }
        var head = Section2.Header(label, null);
        head.Margin = new Thickness(22, 8, 22, 6);
        head.Children.Add(right);
        return head;
    }

    private SmoothBorder RecentSwatch(Color c)
    {
        string hex = ColorBook.Hex(c);
        var b = new SmoothBorder
        {
            Width = SwatchSide,
            Height = SwatchSide,
            CornerRadius = new CornerRadius(5),
            Background = ColorInk.Frozen(c),
            BorderBrush = Theme.P.Edge,
            BorderThickness = new Thickness(1),
            Margin = new Thickness(6, 0, 0, 0),
            Cursor = Cursors.Hand,
            ToolTip = $"{hex}\n{ColorBook.Name(c)}",
        };
        b.MouseLeftButtonDown += (_, e) => e.Handled = true; // the search line keeps the focus
        b.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            RecentClicked?.Invoke(c);
        };
        return b;
    }

    /// A colour: its fill, the name and HEX at the lower left, the two samples with their contrast at the lower right.
    private static FrameworkElement Band(Color c, bool small)
    {
        var ink = ColorInk.On(c);
        var band = new Grid();
        var id = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = small ? new Thickness(16, 0, 0, 11) : new Thickness(26, 0, 0, 20) };
        id.Children.Add(Theme.T(ColorBook.Name(c), small ? 12.5 : 15, ink, Theme.Medium, false));
        var hex = Theme.T(ColorBook.Hex(c), small ? 28 : 46, ink, Theme.Semi, false);
        hex.Margin = new Thickness(-1, small ? 0 : 1, 0, 0);
        id.Children.Add(hex);
        band.Children.Add(id);
        var samples = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = small ? new Thickness(0, 0, 16, 11) : new Thickness(0, 0, 28, 25) };
        samples.Children.Add(Sample(ColorInk.Light, Tr("흰 글자 대비", "Contrast on white text"), ColorBook.Contrast(c, Colors.White), small));
        var black = Sample(ColorInk.Dark, Tr("검은 글자 대비", "Contrast on black text"), ColorBook.Contrast(c, Colors.Black), small);
        black.Margin = new Thickness(small ? 24 : 40, 0, 0, 0);
        samples.Children.Add(black);
        band.Children.Add(samples);
        return new SmoothBorder
        {
            Height = small ? SmallBandHeight : BandHeight,
            Margin = new Thickness(small ? 12 : 16, 0, small ? 12 : 16, 0),
            CornerRadius = Radii.Card(small ? 10 : 12),
            Background = ColorInk.Frozen(c),
            BorderBrush = Theme.P.CardLine,
            BorderThickness = new Thickness(1),
            Child = band,
        };
    }

    /// Words in `ink` on the colour, then their contrast with it and its grade (the grade on a line of its own when small).
    private static StackPanel Sample(SolidColorBrush ink, string label, double ratio, bool small)
    {
        var s = new StackPanel();
        s.Children.Add(Theme.T(Tr("가나다 Aa", "Aa Bb Cc"), small ? 17 : 26, ink, Theme.Semi, false));
        var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, small ? 2 : 6, 0, 0) };
        var words = Theme.T(label, small ? 11.5 : 12.5, ink, Theme.Regular, false);
        words.VerticalAlignment = VerticalAlignment.Center;
        line.Children.Add(words);
        var value = Theme.T(ratio.ToString("0.0", CultureInfo.InvariantCulture) + ":1", small ? 12 : 13.5, ink, Theme.Semi, false);
        value.VerticalAlignment = VerticalAlignment.Center;
        value.Margin = new Thickness(5, 0, 0, 0);
        Typography.SetNumeralAlignment(value, FontNumeralAlignment.Tabular);
        line.Children.Add(value);
        s.Children.Add(line);
        var grade = GradeTag(ink, ratio);
        if (small)
        {
            grade.HorizontalAlignment = HorizontalAlignment.Left;
            grade.Margin = new Thickness(0, 3, 0, 0);
            s.Children.Add(grade);
        }
        else
        {
            grade.Margin = new Thickness(7, 0, 0, 0);
            line.Children.Add(grade);
        }
        return s;
    }

    /// The grade of a ratio as a small tag in the words' own ink, faded under them (no green or red: it sits on any colour).
    internal static SmoothBorder GradeTag(SolidColorBrush ink, double ratio, double size = 11) => new()
    {
        Height = size + 7,
        Padding = new Thickness(6, 0, 6, 0),
        CornerRadius = new CornerRadius(5),
        Background = ColorInk.Faded(ink, GradeFill),
        VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock { Text = ContrastGrade.Label(ratio), FontFamily = Theme.Sans, FontSize = size, FontWeight = Theme.Semi, Foreground = ink, VerticalAlignment = VerticalAlignment.Center },
    };

    /// The tag's fill: its ink at about 15%.
    private const byte GradeFill = 0x26;

    /// A gradient: its fill, a chip on its lower edge for each stop where the stop lies, the CSS under it.
    private static FrameworkElement GradientZone(ColorShow show, bool small)
    {
        double fill = small ? SmallGradientHeight : GradientHeight;
        var zone = new Grid { Height = small ? SmallBandHeight : BandHeight, Margin = new Thickness(small ? 12 : 16, 0, small ? 12 : 16, 0) };
        zone.Children.Add(new SmoothBorder { Height = fill, VerticalAlignment = VerticalAlignment.Top, CornerRadius = Radii.Card(small ? 10 : 12), Background = ColorBook.Brush(show.Stops), BorderBrush = Theme.P.CardLine, BorderThickness = new Thickness(1) });
        var pins = new Canvas { Height = PinHeight, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, fill - PinOverlap, 0, 0), ClipToBounds = false };
        int n = show.Stops.Count;
        var chips = new List<FrameworkElement>(n);
        for (int i = 0; i < n; i++)
        {
            var chip = Pin(show.Stops[i], (int)Math.Round(100.0 * i / (n - 1)), show.Own == show.Stops[i] ? show.OwnLabel ?? "" : null);
            chips.Add(chip);
            pins.Children.Add(chip);
        }
        pins.SizeChanged += (_, _) => PlacePins(chips, pins.ActualWidth);
        zone.Children.Add(pins);
        var css = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom, Height = CssHeight, Margin = new Thickness(2, 0, 2, 0) };
        var name = Theme.T("CSS", 12, Theme.P.TextFaint, null, false);
        name.VerticalAlignment = VerticalAlignment.Center;
        name.Margin = new Thickness(0, 0, 10, 0);
        css.Children.Add(name);
        var code = Theme.T(ColorBook.Css(show.Stops), 12.5, Theme.P.TextDim);
        code.VerticalAlignment = VerticalAlignment.Center;
        css.Children.Add(code);
        zone.Children.Add(css);
        return zone;
    }

    /// The chips where their stops lie (the first and last kept in from the ends), pushed apart where they would touch.
    private static void PlacePins(List<FrameworkElement> chips, double width)
    {
        int n = chips.Count;
        var w = chips.Select(c =>
        {
            c.Measure(new Size(double.PositiveInfinity, PinHeight));
            return c.DesiredSize.Width;
        }).ToArray();
        var x = new double[n];
        for (int i = 0; i < n; i++)
        {
            double at = width * i / (n - 1);
            x[i] = i == 0 ? PinInset : i == n - 1 ? width - PinInset - w[i] : at - w[i] / 2;
        }
        for (int i = 1; i < n; i++) x[i] = Math.Max(x[i], x[i - 1] + w[i - 1] + PinGap);
        for (int i = n - 2; i >= 0; i--) x[i] = Math.Min(x[i], x[i + 1] - w[i] - PinGap);
        for (int i = 0; i < n; i++) Canvas.SetLeft(chips[i], Math.Max(0, x[i]));
    }

    /// A stop's chip: its colour, HEX and place; the view's own colour (`own`, its words) with a ringed dot and those words.
    private static FrameworkElement Pin(Color c, int percent, string? own)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (own is null)
            row.Children.Add(new SmoothBorder { Width = 12, Height = 12, CornerRadius = new CornerRadius(4), Background = ColorInk.Frozen(c), BorderBrush = Theme.P.Edge, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center });
        else
        {
            var dot = new Grid { Width = 15, Height = 15, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
            dot.Children.Add(new Ellipse { Stroke = Theme.P.Text, StrokeThickness = 1.5 });
            dot.Children.Add(new Ellipse { Width = 9, Height = 9, Fill = ColorInk.Frozen(c) });
            row.Children.Add(dot);
        }
        var hex = Theme.T(ColorBook.Hex(c), 12.5, Theme.P.Text, Theme.Medium, false);
        hex.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(hex);
        var at = Theme.T($"{percent}%", 11.5, Theme.P.TextFaint, null, false);
        at.VerticalAlignment = VerticalAlignment.Center;
        at.Margin = new Thickness(7, 0, 0, 0);
        row.Children.Add(at);
        if (own is { Length: > 0 })
        {
            var mark = Theme.T(own, 11.5, Theme.P.TextDim, null, false);
            mark.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(new SmoothBorder { BorderBrush = Theme.P.Edge, BorderThickness = new Thickness(1, 0, 0, 0), Margin = new Thickness(9, 3, 0, 3), Padding = new Thickness(9, 0, 0, 0), Child = mark });
        }
        return new SmoothBorder { Height = PinHeight, CornerRadius = new CornerRadius(8), Background = Theme.P.Solid, BorderBrush = Theme.P.Edge, BorderThickness = new Thickness(1), Padding = new Thickness(8, 0, 10, 0), Child = row };
    }
}
