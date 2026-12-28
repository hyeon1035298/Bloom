using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Addons;

namespace Bloom.Ui;

/// While an island's item is dragged: the three places it can go along the screen's edge, each a pad the size of an
/// island that says where it leads, the one under the pointer lit.
internal sealed class IslandPads : Canvas
{
    /// A pad along the edge, and the least it is deep (DIP).
    private const double Long = 180, Deep = 34;

    /// `face`, over the whole pad, is what lights: what lights it may be see-through, and the wallpaper would be behind it.
    private readonly Dictionary<IslandPlace, (SmoothBorder pad, SmoothBorder face, TextBlock words)> pads = new();
    private IslandPlace? on;

    public IslandPads()
    {
        IsHitTestVisible = false;
        foreach (var place in Enum.GetValues<IslandPlace>())
        {
            var words = Theme.Label("", Row.HomeRest, Theme.P.Text, Theme.Regular, inBorder: true);
            words.HorizontalAlignment = HorizontalAlignment.Center;
            words.TextWrapping = TextWrapping.Wrap;
            words.TextAlignment = TextAlignment.Center;
            var face = new SmoothBorder { Child = words };
            var pad = new SmoothBorder { Child = face, BorderThickness = new Thickness(1) };
            pads.Add(place, (pad, face, words));
            Children.Add(pad);
        }
    }

    /// The place the pointer is at.
    public void Point(IslandPlace place)
    {
        if (on == place) return;
        on = place;
        Paint();
    }

    /// Lays them along the edge of `layout`, in a window at `at` (screen pixels); the place `item` is at now has none.
    public void Lay(TaskbarLayout layout, Int32Rect at, TaskbarPart item)
    {
        double k = layout.Scale, wide = at.Width / k, high = at.Height / k;
        var now = PlaceOf(layout, item);
        foreach (var (place, (pad, face, words)) in pads)
        {
            pad.Visibility = place == now ? Visibility.Collapsed : Visibility.Visible;
            words.Text = Says(place, layout.Upright);
            pad.Width = layout.Upright ? Math.Min(wide, Long / 2) : Long;
            pad.Height = layout.Upright ? Long / 2 : Math.Min(high, Deep);
            double along = place switch { IslandPlace.Start => 0, IslandPlace.Center => 0.5, _ => 1 };
            SetLeft(pad, layout.Upright ? layout.Edge == 4 ? wide - pad.Width : 0 : (wide - pad.Width) * along);
            SetTop(pad, layout.Upright ? (high - pad.Height) * along : layout.Edge == 1 ? 0 : high - pad.Height);
            pad.CornerRadius = face.CornerRadius = Hanging(layout.Edge, Radii.Raised.TopLeft);
        }
        Paint();
    }

    /// Round on the side away from the screen's edge `edge` (1 top, 2 bottom, 3 left, 4 right) alone, as an island is.
    internal static CornerRadius Hanging(int edge, double r) => edge switch
    {
        1 => new CornerRadius(0, 0, r, r),
        3 => new CornerRadius(0, r, r, 0),
        4 => new CornerRadius(r, 0, 0, r),
        _ => new CornerRadius(r, r, 0, 0),
    };

    /// The island the item is on: at an end of the edge, or the one in the middle.
    internal static IslandPlace PlaceOf(TaskbarLayout layout, TaskbarPart item)
    {
        foreach (var p in layout.Parts)
        {
            bool on = item.Rect.X >= p.Rect.X && item.Rect.Y >= p.Rect.Y && item.Rect.X < p.Rect.X + p.Rect.Width && item.Rect.Y < p.Rect.Y + p.Rect.Height;
            if (on && p.Id == "island.start") return IslandPlace.Start;
            if (on && p.Id == "island.end") return IslandPlace.End;
        }
        return IslandPlace.Center;
    }

    private static string Says(IslandPlace place, bool upright) => (place, upright) switch
    {
        (IslandPlace.Center, _) => Tr("가운데로 옮기기", "Move to the center"),
        (IslandPlace.Start, false) => Tr("왼쪽 끝으로 옮기기", "Move to the left end"),
        (IslandPlace.End, false) => Tr("오른쪽 끝으로 옮기기", "Move to the right end"),
        (IslandPlace.Start, true) => Tr("위쪽 끝으로 옮기기", "Move to the top end"),
        _ => Tr("아래쪽 끝으로 옮기기", "Move to the bottom end"),
    };

    private void Paint()
    {
        var ink = Theme.P.Accent.Color;
        foreach (var (place, (pad, face, words)) in pads)
        {
            bool lit = place == on;
            pad.Background = Theme.P.Solid;
            face.Background = lit ? Theme.P.Main : null;
            pad.BorderBrush = lit ? new SolidColorBrush(ink) : Theme.P.PopupLine;
            words.Foreground = lit ? Theme.P.MainInk : Theme.P.TextDim;
        }
    }
}
