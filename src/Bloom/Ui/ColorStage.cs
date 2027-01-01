using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The colour view's stage, across the top of the launcher (in place of a preview pane): the row selected shown big. A
/// colour fills it with its name and HEX large on it and a sample of off-white and off-black words with their contrast
/// and grade (and of the previous colour's words, when there is one); a gradient fills it with chips along its lower edge (each stop's HEX and place, the view's own colour
/// marked) and its CSS under it. Over it the row's label and, on the right, the recent colours as swatches to click.
internal sealed class ColorStage : StackPanel
{
    private const double BandHeight = ColorBand.RegularHeight, SmallBandHeight = ColorBand.CompactHeight;
    private const double GradientHeight = BandHeight - 40, SmallGradientHeight = SmallBandHeight - 40;
    private const double PinHeight = 26, PinOverlap = 13, PinInset = 18, PinGap = 6, CssHeight = 19;

    /// A swatch of the recent ones was clicked.
    public Action<Color>? RecentClicked;

    /// Draws `show` (nothing: the stage is empty) with `recent` over it; `small` for a short launcher.
    public void Show(ColorShow? show, IReadOnlyList<Color> recent, bool small)
    {
        Children.Clear();
        if (show is null || show.Stops.Count == 0) return;
        Children.Add(Head(show.Label, recent));
        Children.Add(show.Gradient ? GradientZone(show, small) : ColorBand.Make(show.Stops[0], show.Previous, small));
    }

    /// The header line: the label as a list header has it, the recent colours at its right end.
    private FrameworkElement Head(string label, IReadOnlyList<Color> recent)
    {
        var right = new StackPanel { Orientation = Orientation.Horizontal };
        if (recent.Count > 0)
        {
            var words = Theme.T(Tr("최근 색", "Recent Colors"), 11.5, Theme.P.TextFaint, null, false);
            words.VerticalAlignment = VerticalAlignment.Center;
            words.Margin = new Thickness(0, 0, 4, 0);
            right.Children.Add(words);
            foreach (var c in recent) right.Children.Add(ColorBand.Recent(c, RecentClicked));
        }
        return Section2.Header(label, null, extra: right);
    }


    /// The grade of a ratio as a small tag in the words' own ink, faded under them (no green or red: it sits on any colour).
    internal static SmoothBorder GradeTag(SolidColorBrush ink, double ratio, double size = 11) => new()
    {
        Height = size + 7,
        Padding = new Thickness(6, 0, 6, 0),
        CornerRadius = Radii.Key,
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
        var zone = new Grid { Height = small ? SmallBandHeight : BandHeight, Margin = new Thickness(LauncherSpace.Side, 0, LauncherSpace.Side, 0) };
        zone.Children.Add(new SmoothBorder { Height = fill, VerticalAlignment = VerticalAlignment.Top, CornerRadius = Radii.Raised, Background = ColorBook.Brush(show.Stops), BorderBrush = Theme.P.CardLine, BorderThickness = new Thickness(1) });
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
        var code = Theme.T(ColorBook.Css(show.Stops), TextSize.Aside, Theme.P.TextDim);
        code.VerticalAlignment = VerticalAlignment.Center;
        css.Children.Add(code);
        zone.Children.Add(css);
        return zone;
    }

    private static void PlacePins(List<FrameworkElement> chips, double width)
    {
        var w = chips.Select(c =>
        {
            c.Measure(new Size(double.PositiveInfinity, PinHeight));
            return c.DesiredSize.Width;
        }).ToArray();
        var x = Places(w, width, PinInset, PinGap);
        for (int i = 0; i < x.Length; i++) Canvas.SetLeft(chips[i], Math.Max(0, x[i]));
    }

    /// Chips as wide as `w` where their stops lie across `width` (the first and last `inset` from the ends), pushed apart
    /// to `gap` where they would touch.
    internal static double[] Places(double[] w, double width, double inset, double gap)
    {
        int n = w.Length;
        var x = new double[n];
        for (int i = 0; i < n; i++)
        {
            double at = width * i / (n - 1);
            x[i] = i == 0 ? inset : i == n - 1 ? width - inset - w[i] : at - w[i] / 2;
        }
        for (int i = 1; i < n; i++) x[i] = Math.Max(x[i], x[i - 1] + w[i - 1] + gap);
        for (int i = n - 2; i >= 0; i--) x[i] = Math.Min(x[i], x[i + 1] - w[i] - gap);
        return x;
    }

    /// A stop's chip: its colour, HEX and place; the view's own colour (`own`, its words) with a ringed dot and those words.
    private static FrameworkElement Pin(Color c, int percent, string? own)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (own is null)
            row.Children.Add(new SmoothBorder { Width = 12, Height = 12, CornerRadius = Radii.Control(12), Background = ColorInk.Frozen(c), BorderBrush = Theme.P.Edge, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center });
        else
        {
            var dot = new Grid { Width = 15, Height = 15, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
            dot.Children.Add(new Ellipse { Stroke = Theme.P.Text, StrokeThickness = 1.5 });
            dot.Children.Add(new Ellipse { Width = 9, Height = 9, Fill = ColorInk.Frozen(c) });
            row.Children.Add(dot);
        }
        var hex = Theme.T(ColorBook.Hex(c), TextSize.Aside, Theme.P.Text, Theme.Medium, false);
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
        return new SmoothBorder { Height = PinHeight, CornerRadius = Radii.Control(PinHeight), Background = Theme.P.Solid, BorderBrush = Theme.P.Edge, BorderThickness = new Thickness(1), Padding = new Thickness(8, 0, 10, 0), Child = row };
    }
}
