using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Bloom.Ui.Board;

/// One button of the bottom row: its icon over its name, on a lighter plane while it is on. In a narrow row the name
/// goes and the tooltip carries it. A stroke under the icon shows the colour the tool draws in, a badge how many messages
/// wait.
internal sealed class BoardToolButton
{
    internal const double Wide = 52;
    private const double Tall = 44, NarrowTall = 30;
    private const double IconBox = 18, IconUnits = 18, NameSize = 12;
    private const double InkWide = 14, InkTall = 3, BadgeSize = 17;

    private readonly TextBlock name;
    private readonly FrameworkElement icon;
    private readonly bool filled;
    private readonly Rectangle ink;
    private readonly SmoothBorder badge;
    private readonly TextBlock badgeText;
    private bool lit;

    public BoardToolButton(string name, string tip, FrameworkElement icon, Action click, bool filled = false)
    {
        this.icon = icon;
        this.filled = filled;
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;
        this.name = Theme.T(name, NameSize, Theme.P.TextDim);
        this.name.MaxWidth = Wide - 4;
        this.name.HorizontalAlignment = HorizontalAlignment.Center;
        this.name.Margin = new Thickness(0, 1, 0, 0);

        // every button keeps the stroke's room, so that the icons and names of the row stay on one line
        ink = new Rectangle { Width = InkWide, Height = InkTall, RadiusX = InkTall / 2, RadiusY = InkTall / 2 };
        var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        column.Children.Add(new Border { Height = IconBox, Child = icon });
        column.Children.Add(ink);
        column.Children.Add(this.name);

        badgeText = Theme.Label("", 12, Theme.P.AccentInk, Theme.Semi, inBorder: true);
        badgeText.HorizontalAlignment = HorizontalAlignment.Center;
        badge = new SmoothBorder
        {
            MinWidth = BadgeSize,
            Height = BadgeSize,
            CornerRadius = new CornerRadius(BadgeSize / 2),
            Background = Theme.P.Accent,
            Padding = new Thickness(4, 0, 4, 1),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
            Child = badgeText,
        };
        var layers = new Grid();
        layers.Children.Add(column);
        layers.Children.Add(badge);

        var face = new InvokeBorder(click)
        {
            Role = () => Radii.Row,
            VerticalAlignment = VerticalAlignment.Center,
            Child = layers,
        };
        Face = face;
        SetTip(tip);
        AutomationProperties.SetName(Face, name);
        ButtonPress.On(face, _ => Paint());
        face.TakePointer();
        face.TakeKeyboard();
        SetNarrow(null);
        Paint();
    }

    public SmoothBorder Face { get; }

    /// An icon given as a path in an 18-unit box, at its own place in it.
    public static Path Drawn(string path, bool filled)
    {
        var geometry = Geometry.Parse(path);
        geometry.Freeze();
        var bounds = geometry.Bounds;
        return new Path
        {
            Data = geometry,
            Width = IconUnits,
            Height = IconUnits,
            Stretch = Stretch.None,
            StrokeThickness = filled ? 0 : 1.3,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            RenderTransform = new TranslateTransform((IconUnits - bounds.Width) / 2 - bounds.X, (IconUnits - bounds.Height) / 2 - bounds.Y),
        };
    }

    public void SetTip(string tip) => Face.ToolTip = tip;

    public void SetLit(bool on)
    {
        lit = on;
        AutomationProperties.SetItemStatus(Face, on ? Tr("선택됨", "Selected") : "");
        Paint();
    }

    /// Without its name and `width` wide; null: with its name, at its own width.
    public void SetNarrow(double? width)
    {
        bool on = width is not null;
        Face.Width = width ?? Wide;
        Face.Height = on ? NarrowTall : Tall;
        name.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        ink.Visibility = on && ink.Fill is null ? Visibility.Collapsed : Visibility.Visible;
        badge.Margin = on ? new Thickness(0, 1, -1, 0) : new Thickness(0, 3, 5, 0);
    }

    /// The colour the tool draws in.
    public void SetInk(Brush brush)
    {
        ink.Fill = brush;
        ink.Visibility = Visibility.Visible;
    }

    public void SetBadge(int count)
    {
        const int Most = 99;
        badgeText.Text = count > Most ? Most.ToString(CultureInfo.InvariantCulture) + "+" : count.ToString(CultureInfo.InvariantCulture);
        badge.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    public void Paint()
    {
        var p = Theme.P;
        Face.Background = lit ? (p.ContrastTheme ? p.Main : p.SegOn) : Face.IsMouseOver ? p.Hover : Brushes.Transparent;
        Brush words = lit && p.ContrastTheme ? p.MainInk : lit || Face.IsMouseOver ? p.Text : p.TextDim;
        name.Foreground = words;
        if (icon is Path path)
        {
            path.Fill = filled ? words : null;
            path.Stroke = filled ? null : words;
        }
        else if (icon is TextBlock glyph) glyph.Foreground = words;
    }
}
