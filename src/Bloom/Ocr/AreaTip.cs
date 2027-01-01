using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Bloom.Ui;

namespace Bloom.Ocr;

/// The hint at the bottom of an overlay: what the pointer can do now, and quieter after it the key that ends the pick.
internal sealed class AreaTip : SmoothBorder
{
    private readonly TextBlock words, key;

    public AreaTip()
    {
        words = Theme.T("", DrawTheme.LabelSize, DrawTheme.Bright, Theme.Regular, false);
        key = Theme.T("", DrawTheme.LabelSize, DrawTheme.Named, null, false);
        key.Margin = new Thickness(7, 0, 0, 0);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(words);
        row.Children.Add(key);
        Height = DrawTheme.LabelHeight;
        Background = DrawTheme.Plane;
        BorderBrush = DrawTheme.PlaneEdge;
        BorderThickness = new Thickness(1);
        Role = () => Radii.Control(DrawTheme.LabelHeight);
        Padding = new Thickness(DrawTheme.LabelInset, 0, DrawTheme.LabelInset, 0);
        IsHitTestVisible = false;
        Child = row;
    }

    public void Say(string text, string after)
    {
        (words.Text, key.Text) = (text, after);
        key.Visibility = after.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    /// Shown in the middle of the `room` overlay where Top puts it (all DIPs), or not at all.
    public void Place(Size room, Rect work, Rect? island, IReadOnlyList<Rect> taken)
    {
        Visibility = Visibility.Visible; // a collapsed one has no size to place
        Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        if (Top(DesiredSize, room, work, island, taken) is not { } top)
        {
            Visibility = Visibility.Collapsed;
            return;
        }
        Canvas.SetLeft(this, Math.Max(0, (room.Width - DesiredSize.Width) / 2));
        Canvas.SetTop(this, top);
    }

    private const double Gap = 28, IslandGap = 12;

    /// The hint's top (DIPs) in a `room` overlay: `Gap` over the work area's bottom, or over the island when it would sit
    /// on it; at the work area's top, or under the island there, when the area, its label or its bar (`taken`) is in the
    /// way. null when both places are taken: it covers none of them.
    internal static double? Top(Size tip, Size room, Rect work, Rect? island, IReadOnlyList<Rect> taken)
    {
        Rect At(double y) => new((room.Width - tip.Width) / 2, y, tip.Width, tip.Height);
        double bottom = work.Bottom - Gap - tip.Height, top = work.Top + Gap;
        if (island is { } low && low.IntersectsWith(At(bottom))) bottom = low.Top - IslandGap - tip.Height;
        if (island is { } high && high.IntersectsWith(At(top))) top = high.Bottom + IslandGap;
        foreach (double y in new[] { bottom, top })
        {
            bool clear = true;
            foreach (var box in taken) clear &= !box.IntersectsWith(At(y));
            if (clear) return y;
        }
        return null;
    }
}
