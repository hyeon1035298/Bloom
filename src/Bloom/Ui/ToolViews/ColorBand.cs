using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using Bloom.Core;

namespace Bloom.Ui;

/// The colour remains a sample, not a theme surface. Keep the ratios and grades intact when a translated label must trim.
internal static class ColorBand
{
    public const double RegularHeight = 141, CompactHeight = 115;

    public static SmoothBorder Make(Color color, Color? previous, bool small)
    {
        var seen = ColorPair.Over(color, Theme.P.Solid.Color);
        var ink = ColorInk.On(seen);
        var content = new Grid();
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        content.RowDefinitions.Add(new RowDefinition());
        var id = new DockPanel();
        var hex = Theme.T(ColorCss.Hex(color), small ? 21 : 24, ink, Theme.Medium, false);
        DockPanel.SetDock(hex, Dock.Left);
        id.Children.Add(hex);
        string name = ColorBook.Name(color);
        var title = Theme.T(name, TextSize.Note, ink);
        title.TextAlignment = TextAlignment.Right;
        title.ToolTip = name;
        title.Margin = new Thickness(12, 0, 0, 0);
        id.Children.Add(title);
        content.Children.Add(id);

        var samples = new UniformGrid { Rows = 1, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(-6, 8, -6, 0) };
        samples.Children.Add(Sample(Tr("흰 글자 대비", "Contrast on white text"), ColorInk.Light, ink, ColorBook.Contrast(seen, Colors.White)));
        samples.Children.Add(Sample(Tr("검은 글자 대비", "Contrast on black text"), ColorInk.Dark, ink, ColorBook.Contrast(seen, Colors.Black)));
        if (previous is { } before)
        {
            var sample = Sample(Tr("이전 색 대비", "Contrast with previous color"), ColorInk.Frozen(before), ink, ColorBook.Contrast(seen, before), before);
            samples.Children.Add(sample);
        }
        Grid.SetRow(samples, 1);
        content.Children.Add(samples);
        return new SmoothBorder
        {
            Role = () => Radii.Card,
            Margin = new Thickness(LauncherSpace.Side, 0, LauncherSpace.Side, 0),
            Padding = small ? new Thickness(14, 10, 14, 10) : new Thickness(16, 12, 16, 14),
            MinHeight = small ? CompactHeight : RegularHeight,
            Background = ColorInk.Frozen(seen),
            BorderBrush = Theme.P.CardLine,
            BorderThickness = new Thickness(1),
            Child = content,
        };
    }

    private static StackPanel Sample(string label, SolidColorBrush sample, SolidColorBrush ink, double ratio, Color? previous = null)
    {
        var group = new StackPanel { Margin = new Thickness(6, 0, 6, 0) };
        var example = new DockPanel();
        if (previous is not null)
        {
            var chip = new SmoothBorder
            {
                Width = 12,
                Height = 12,
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                BorderBrush = ColorInk.Faded(ink, 0x59),
                Background = sample,
                Margin = new Thickness(0, 0, 5, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            DockPanel.SetDock(chip, Dock.Left);
            example.Children.Add(chip);
        }
        example.Children.Add(Theme.T(Tr("가나다 Aa", "Aa Bb Cc"), 16, sample, Theme.Medium));
        group.Children.Add(example);

        var line = new DockPanel { Margin = new Thickness(0, 3, 0, 0) };
        var grade = ColorStage.GradeTag(ink, ratio);
        DockPanel.SetDock(grade, Dock.Right);
        line.Children.Add(grade);
        string value = ratio.ToString("0.0", CultureInfo.InvariantCulture) + ":1";
        var text = Theme.T(value, TextSize.Small, ink, Theme.Medium, false);
        Typography.SetNumeralAlignment(text, FontNumeralAlignment.Tabular);
        text.Margin = new Thickness(4, 0, 6, 0);
        DockPanel.SetDock(text, Dock.Right);
        line.Children.Add(text);
        line.Children.Add(Theme.T(label, TextSize.Small, ink));
        group.Children.Add(line);
        string description = $"{label} {value}";
        if (previous is { } before) description += $"\n{ColorBook.Hex(before)}\n{ColorBook.Name(before)}";
        group.ToolTip = description;
        AutomationProperties.SetName(group, description);
        return group;
    }

    public static InvokeBorder Recent(Color color, Action<Color>? pick)
    {
        var p = Theme.P;
        string description = $"{ColorBook.Hex(color)}\n{ColorBook.Name(color)}";
        var dot = new SmoothBorder
        {
            Width = 18,
            Height = 18,
            CornerRadius = new CornerRadius(9),
            Background = ColorInk.Frozen(color),
            BorderBrush = p.Edge,
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var face = new InvokeBorder(() => pick?.Invoke(color))
        {
            Width = 26,
            Height = 26,
            CornerRadius = new CornerRadius(13),
            Margin = new Thickness(2, 0, 0, 0),
            Background = Brushes.Transparent,
            ToolTip = description,
            Child = dot,
        };
        AutomationProperties.SetName(face, description);
        face.TakePointer(plane: true);
        face.TakeKeyboard();
        return face;
    }
}
