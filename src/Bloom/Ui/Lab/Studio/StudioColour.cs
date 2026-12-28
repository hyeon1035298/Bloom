using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Core;

namespace Bloom.Ui;

/// Colours in the lab's columns: a swatch, a "#RRGGBB" field with one, the bar of a picture's colours by their share.
internal static class StudioColour
{
    private const double BarHeight = 10, FieldSwatch = 18;

    public static ColourSwatch Swatch(string hex, double side = 16) =>
        new(hex, side, side, default) { Role = () => new CornerRadius(side * 0.28) };

    /// "#RRGGBB" typed into (empty: no colour yet), its swatch before it; `take` gets it tidied. `tail` at its end ("4%").
    public static StudioField Field(string hex, Action<string> take, FrameworkElement? tail = null)
    {
        var swatch = Swatch(hex, FieldSwatch);
        void Follow(string value)
        {
            swatch.Show(value);
            swatch.Opacity = value.Length > 0 ? 1 : 0;
        }
        Follow(hex);
        return new StudioField(null, hex, text =>
        {
            if (Tidy(text) is not { } next) return false;
            Follow(next);
            take(next);
            return true;
        }, tail, swatch, Tr("색", "Color"))
        { Follows = Follow };
    }

    /// "#RRGGBB" in capitals from what was typed (the # may be left out); null when it is no colour.
    public static string? Tidy(string text)
    {
        string t = text.Trim();
        if (!t.StartsWith('#')) t = "#" + t;
        return ColorBook.Parse(t) is { } c ? ColorBook.Hex(c) : null;
    }

    /// "41%"; under one percent "1% 미만".
    public static string Percent(double share)
    {
        int whole = (int)Math.Round(share * 100);
        return whole > 0 ? whole.ToString(CultureInfo.InvariantCulture) + "%" : Tr("1% 미만", "Under 1%");
    }

    /// The colours side by side, each as wide as its share.
    public static FrameworkElement Bar(IReadOnlyList<(string Hex, double Share)> colours)
    {
        var g = new Grid { Height = BarHeight, ClipToBounds = true };
        foreach (var (hex, share) in colours)
        {
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.01, share), GridUnitType.Star) });
            var part = new Border { Background = new SolidColorBrush(ColorBook.Parse(hex) ?? Colors.Gray) };
            Grid.SetColumn(part, g.ColumnDefinitions.Count - 1);
            g.Children.Add(part);
        }
        void Cut()
        {
            if (g.RenderSize.Width > 0) g.Clip = SmoothBorder.Shape(new Rect(g.RenderSize), Radii.Bar(BarHeight), 0);
        }
        g.SizeChanged += (_, _) => Cut();
        return new SmoothBorder { Child = g, Margin = new Thickness(18, 2, 18, 8), Look = _ => Cut() }; // each style has its own corner
    }

    /// The share `hex` has among `colours`; null when it is none of them.
    public static double? ShareOf(string hex, IEnumerable<(string Hex, double Share)> colours) =>
        colours.Where(c => string.Equals(c.Hex, hex, StringComparison.OrdinalIgnoreCase)).Select(c => (double?)c.Share).FirstOrDefault();
}
