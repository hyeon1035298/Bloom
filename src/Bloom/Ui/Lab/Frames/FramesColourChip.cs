using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Lab;

namespace Bloom.Ui;

/// The background colour of a frame: a chip showing the colour and its code; a click opens a small card with a few soft
/// colours to pick from and a field for a code of one's own.
internal sealed class FramesColourChip : SmoothBorder
{
    private const double CardWidth = 264, Dot = 22;
    private static readonly string[] Presets = ["#EEF1F6", "#F6EFEA", "#EAF3EE", "#F3EAF2", "#DDE3EE", "#2B2D36", "#FF7A9E", "#7AA7FF"];

    private readonly SolidColorBrush fill = new(Colors.Transparent);
    private readonly TextBlock code = Theme.T("", 12, Theme.P.Text, Theme.Medium, false);
    private readonly Popup popup;
    private readonly ColourField field = new(null);

    /// A colour was chosen: its "#RRGGBB".
    public event Action<string>? Picked;

    public FramesColourChip()
    {
        Height = 30;
        Role = () => Radii.Control(8, 30);
        Padding = new Thickness(8, 0, 12, 0);
        Cursor = Cursors.Hand;
        ButtonLook.Apply(this);
        var swatch = new SmoothBorder
        {
            Width = 14,
            Height = 14,
            CornerRadius = new CornerRadius(4),
            Background = fill,
            BorderBrush = Theme.P.EdgeStrong,
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        line.Children.Add(swatch);
        line.Children.Add(code);
        Child = line;

        var dots = new WrapPanel { Margin = new Thickness(10, 10, 10, 6) };
        foreach (string hex in Presets) dots.Children.Add(PresetDot(hex));
        field.Margin = new Thickness(10, 4, 10, 10);
        field.Applied += Choose;
        field.Done = Close;
        var content = new StackPanel();
        content.Children.Add(dots);
        content.Children.Add(field);
        popup = new Popup
        {
            Child = MenuCard.Make(content, new Thickness(0), width: CardWidth),
            AllowsTransparency = true,
            StaysOpen = false,
            PopupAnimation = PopupAnimation.None,
            PlacementTarget = this,
            Placement = PlacementMode.Bottom,
            HorizontalOffset = -MenuCard.Room.Left,
            VerticalOffset = -MenuCard.Room.Top + 4,
        };
        MouseLeftButtonUp += (_, e) =>
        {
            Open();
            e.Handled = true;
        };
    }

    /// Shows `hex` ("#RRGGBB") without raising Picked.
    public void Show(string hex)
    {
        code.Text = hex;
        if (FramesSettings.TryColour(hex, out var c)) fill.Color = c;
        field.Show(hex);
    }

    private void Close() => popup.IsOpen = false;

    private void Open()
    {
        if (popup.Child is SmoothBorder card) MenuCard.Open(card);
        popup.IsOpen = true;
    }

    private void Choose(string hex)
    {
        Show(hex);
        popup.IsOpen = false;
        Picked?.Invoke(hex);
    }

    private SmoothBorder PresetDot(string hex)
    {
        FramesSettings.TryColour(hex, out var c);
        var dot = new SmoothBorder
        {
            Width = Dot,
            Height = Dot,
            CornerRadius = new CornerRadius(Dot / 2),
            Background = new SolidColorBrush(c),
            BorderBrush = Theme.P.EdgeStrong,
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 8, 6),
            Cursor = Cursors.Hand,
            ToolTip = hex,
        };
        dot.MouseLeftButtonUp += (_, e) =>
        {
            Choose(hex);
            e.Handled = true;
        };
        return dot;
    }
}
