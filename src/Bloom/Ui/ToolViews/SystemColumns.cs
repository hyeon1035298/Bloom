using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// Where the sections of the system view go (Section.Place): each under its header in the left column or the right one, and
/// all under one another, in the order they were made, where two columns do not fit. That order is the keyboard's, so a
/// narrow launcher goes through them from top to bottom. As in SideColumns a section's box goes LauncherSpace.Side past what
/// stands in it on both sides.
internal sealed class SystemColumns : Panel
{
    /// Between two columns' sheets, and the room over a section under another, past its header's own.
    private const double Gap = 16, Between = 8;

    /// The right column's part of the width: the least it is beside the other, and the most, as a name and its switch far
    /// apart are hard to read together. The left one has the rest.
    private const double RightPart = 0.42, RightLeast = 256, RightMost = 460;

    /// A section's title: its size, and its line, which takes a dip each of the room a header keeps over and under it.
    private const double TitleSize = 14, TitleHeight = LauncherSpace.HeadHeight + 2, NoteGap = 12;

    private readonly HashSet<UIElement> right = [];

    /// The section in the left column or, with `beside`, in the right one. `note`: a small one at the end of its header.
    /// `into`: the sheet its rows go on; null: they are sheets themselves.
    public Func<Panel, Panel> In(bool beside, string title, string? note = null, Func<Panel>? into = null) => list =>
    {
        if (Parent is null)
        {
            // drawn anew with the same sections (another theme): what it still holds is no row of the list any more
            Children.Clear();
            right.Clear();
            list.Children.Add(this);
        }
        var section = new StackPanel { Children = { Head(title, note) } };
        if (beside) right.Add(section);
        Children.Add(section);
        if (into is null) return section;
        var rows = into();
        section.Children.Add(rows.Parent as FrameworkElement ?? rows);
        return rows;
    };

    private static Grid Head(string title, string? note)
    {
        var head = new Grid
        {
            Height = TitleHeight,
            Margin = new Thickness(LauncherSpace.Side, LauncherSpace.HeadAbove - 1, LauncherSpace.Side, LauncherSpace.HeadBelow - 1),
            ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition() },
            Children = { Theme.T(title, TitleSize, Theme.P.Text, Theme.Medium) },
        };
        if (note is null) return head;
        var words = Theme.T(note, TextSize.Small, Theme.P.TextFaint);
        words.HorizontalAlignment = HorizontalAlignment.Right;
        words.Margin = new Thickness(NoteGap, 0, 0, 0);
        words.ToolTip = note; // a device's name may be cut
        Grid.SetColumn(words, 1);
        head.Children.Add(words);
        return head;
    }

    /// How wide the sheets of the two columns are in `width`; null: they do not fit side by side.
    internal static (double Left, double Right)? Split(double width)
    {
        double both = width - 2 * LauncherSpace.Side - Gap, beside = Math.Min(Math.Floor(both * RightPart), RightMost);
        return beside < RightLeast ? null : (both - beside, beside);
    }

    /// Each section's place across `width` and down, by the height it asks for once `measure` has seen its width.
    private double Lay(double width, Action<UIElement, double>? measure, Action<UIElement, Rect>? arrange)
    {
        var split = Split(width);
        double leftEnd = 0, rightEnd = 0;
        foreach (UIElement section in InternalChildren)
        {
            bool beside = split is not null && right.Contains(section);
            double wide = split is { } at ? (beside ? at.Right : at.Left) + 2 * LauncherSpace.Side : width;
            measure?.Invoke(section, wide);
            ref double end = ref leftEnd;
            if (beside) end = ref rightEnd;
            if (end > 0) end += Between;
            arrange?.Invoke(section, new Rect(beside ? split!.Value.Left + Gap : 0, end, wide, section.DesiredSize.Height));
            end += section.DesiredSize.Height;
        }
        return Math.Max(leftEnd, rightEnd);
    }

    protected override Size MeasureOverride(Size availableSize) =>
        new(availableSize.Width, Lay(availableSize.Width, (section, wide) => section.Measure(new Size(wide, double.PositiveInfinity)), null));

    protected override Size ArrangeOverride(Size finalSize)
    {
        Lay(finalSize.Width, null, (section, place) => section.Arrange(place));
        return finalSize;
    }
}
