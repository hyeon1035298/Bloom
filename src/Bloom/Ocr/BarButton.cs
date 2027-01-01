using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Bloom.Ui;

namespace Bloom.Ocr;

/// A button of the bar beside a picked area: an icon over its name, or an icon alone. The chosen one lies on a plane a
/// little lighter than the bar.
internal sealed class BarButton : SmoothBorder
{
    /// How tall a button with a name is, and one without.
    public const double Tall = 52, Low = 32;

    private readonly Brush rest;
    private bool chosen;

    private BarButton(FrameworkElement content, string tip, Action click, Brush rest)
    {
        this.rest = rest;
        content.HorizontalAlignment = HorizontalAlignment.Center;
        content.VerticalAlignment = VerticalAlignment.Center;
        Background = Brushes.Transparent;
        Child = content;
        ToolTip = tip;
        Cursor = Cursors.Hand;
        MouseEnter += (_, _) =>
        {
            if (!chosen) Background = DrawTheme.Hover;
        };
        MouseLeave += (_, _) =>
        {
            if (!chosen) Background = Brushes.Transparent;
        };
        MouseLeftButtonUp += (_, e) =>
        {
            click();
            e.Handled = true;
        };
    }

    /// An icon over its name.
    public static BarButton Named(FrameworkElement icon, string name, string tip, Action click)
    {
        var column = new StackPanel();
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        column.Children.Add(icon);
        var word = Theme.T(name, 12, DrawTheme.Named, null, false);
        word.HorizontalAlignment = HorizontalAlignment.Center;
        word.Margin = new Thickness(0, 5, 0, 0);
        column.Children.Add(word);
        var button = new BarButton(column, tip, click, DrawTheme.Named) { MinWidth = 54, Height = Tall, Padding = new Thickness(7, 0, 7, 0), Role = () => Radii.Control(Tall) };
        Tint(column, DrawTheme.Named);
        return button;
    }

    /// An icon alone.
    public static BarButton Plain(FrameworkElement icon, string tip, Action click)
    {
        Tint(icon, DrawTheme.Tool);
        return new BarButton(icon, tip, click, DrawTheme.Tool) { Width = Low, Height = Low, Role = () => Radii.Control(Low) };
    }

    /// Shown as the chosen one: on `plane`, its icon and name in `ink`.
    public void Choose(bool on, Brush plane, Brush ink)
    {
        chosen = on;
        Background = on ? plane : IsMouseOver ? DrawTheme.Hover : Brushes.Transparent;
        Tint(Child, on ? ink : rest);
    }

    /// Whether it has something to do now: without, it is dim and can't be pressed.
    public void Can(bool can)
    {
        IsHitTestVisible = can;
        if (!can) Background = Brushes.Transparent;
        Tint(Child, can ? rest : DrawTheme.Off);
    }

    private static void Tint(object? child, Brush ink)
    {
        switch (child)
        {
            case TextBlock words:
                words.Foreground = ink;
                break;
            case Panel panel:
                foreach (var c in panel.Children) Tint(c, ink);
                break;
            case Border { Child: null } line: // a line's thickness, shown as one
                line.Background = ink;
                break;
            case Path shape: // the four-point star
                shape.Fill = ink;
                break;
            case Ellipse: // a stroke colour is shown in its own ink
                break;
            case Shape drawn: // 직선 and 사각형, drawn as outlines
                drawn.Stroke = ink;
                break;
        }
    }

    /// The line between two groups of buttons.
    public static Border Rule(double height) => new() { Width = 1, Height = height, Margin = new Thickness(5, 0, 5, 0), Background = DrawTheme.Rule };

    /// One plane of the bar around its buttons. A press on it is its own, never the start of a new area.
    public static SmoothBorder Plane(Panel row, double padding)
    {
        var plane = new SmoothBorder
        {
            Background = DrawTheme.Plane,
            BorderBrush = DrawTheme.PlaneEdge,
            BorderThickness = new Thickness(1),
            Role = () => Radii.Menu,
            Padding = new Thickness(padding),
            Child = row,
            Cursor = Cursors.Arrow,
        };
        plane.MouseLeftButtonDown += (_, e) => e.Handled = true;
        return plane;
    }
}
