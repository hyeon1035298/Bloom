using System;
using System.Windows;
using System.Windows.Controls;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.Ocr;

/// The small plane at an area's top left corner: its size in physical pixels, and over a lit window the app's name before
/// it. Over the area, or inside its corner for a window that is only pointed at and at the top of the screen.
internal sealed class AreaLabel : SmoothBorder
{
    private const double Tall = DrawTheme.LabelHeight, Inset = DrawTheme.LabelInset;

    /// How far up from the area it reaches when it stands over it.
    public const double Over = Tall + Inset;

    private readonly TextBlock icon, name, size;

    public AreaLabel()
    {
        icon = Theme.Glyph(G.App, 12, DrawTheme.Bright);
        name = Theme.T("", DrawTheme.LabelSize, DrawTheme.Bright, Theme.Regular, false);
        size = Theme.T("", DrawTheme.LabelSize, DrawTheme.Bright, Theme.Regular, false);
        icon.Margin = name.Margin = new Thickness(0, 0, 7, 0);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(icon);
        row.Children.Add(name);
        row.Children.Add(size);
        Height = Tall;
        Background = DrawTheme.Plane;
        BorderBrush = DrawTheme.PlaneEdge;
        BorderThickness = new Thickness(1);
        Role = () => Radii.Control(Tall);
        Padding = new Thickness(Inset, 0, Inset, 0);
        IsHitTestVisible = false;
        Child = row;
    }

    /// `target`: what a click would pick, called `called`; null for an area of its own.
    public void Say(ScreenRect area, AreaTarget? target, string called)
    {
        icon.Text = (target is { Whole: true } ? G.Screen : G.App).ToString();
        name.Text = called;
        icon.Visibility = target is null ? Visibility.Collapsed : Visibility.Visible;
        name.Visibility = called.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        size.Text = $"{area.Width} × {area.Height}";
        size.Foreground = target is null ? DrawTheme.Bright : DrawTheme.Named;
    }

    /// At the corner of `area` (DIPs) in the `room` overlay. `within`: inside it, where it is large enough for that.
    public void Place(Rect area, Size room, bool within)
    {
        Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        bool large = area.Height >= Tall + 2 * Inset;
        bool over = !(within && large) && area.Y >= Over;
        double top = over ? area.Y - Over : within && !large ? area.Bottom + Inset : Math.Max(0, area.Y) + Inset;
        double left = over ? area.X - 2 : Math.Max(0, area.X) + (within && !large ? 0 : Inset);
        Canvas.SetLeft(this, Math.Clamp(left, 4, Math.Max(4, room.Width - DesiredSize.Width - 4)));
        Canvas.SetTop(this, top);
    }
}
