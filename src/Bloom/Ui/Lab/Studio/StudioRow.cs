using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui;

/// One line of the left column: what stands for it (a small picture, a swatch, a glyph), a faint tag before its name
/// ("L3"), the name and what is at its end. The chosen one lies on a plane.
internal sealed class StudioRow : StudioChoice
{
    /// The side of the small picture at a row's front, and its corner.
    public const double Lead = 26;
    public static CornerRadius LeadCorner => Radii.Key;

    public StudioRow(FrameworkElement? lead, string text, FrameworkElement? tail = null, string? tag = null, double height = PickerSpace.Row)
    {
        Height = height;
        Margin = new Thickness(8, 0, 8, 0);
        Padding = new Thickness(10, 0, 10, 0);
        var row = new DockPanel();
        if (lead is not null)
        {
            lead.Margin = new Thickness(0, 0, 10, 0);
            lead.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(lead);
        }
        if (tail is not null)
        {
            tail.Margin = new Thickness(8, 0, 0, 0);
            tail.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(tail, Dock.Right);
            row.Children.Add(tail);
        }
        if (tag is not null)
        {
            var before = Theme.T(tag, TextSize.Aside, Theme.P.TextOnFrame, Theme.Regular, false);
            before.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(before);
        }
        var name = ToolWords.Name(text);
        name.ToolTip = text;
        row.Children.Add(name);
        Child = row;
        Bind(() => Picked?.Invoke(), tag is null ? text : $"{tag} {text}");
    }

    public event Action? Picked;

    /// Faint words for a row's end.
    public static TextBlock Meta(string text, Brush? ink = null) => Theme.T(text, TextSize.Aside, ink ?? Theme.P.TextOnFrame, ink is null ? Theme.Regular : Theme.Semi, false);
}
