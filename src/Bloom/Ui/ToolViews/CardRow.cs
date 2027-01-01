using System;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// Rows drawn as cards, for the views that show their things side by side (timers, the calendar's day, the system
/// switches): a row to the keyboard and the mouse like any other, a filled card with a thin line round it to the eye.
internal static class CardRow
{
    /// Half of `gap` on every side: the room between two cards of a grid (ViewBoard.Cards).
    public static Thickness Margins(double gap) => new(gap / 2);

    /// `r` as a card, on a lighter plane while chosen. `chosen` is told as the card is chosen or let go;
    /// then only what is in `toned` is lit for the plane under it.
    public static Row Dress(Row r, Action<bool>? chosen = null, FrameworkElement[]? toned = null)
    {
        r.Role = () => Radii.Raised;
        Outline(r);
        ButtonPress.On(r);
        if (chosen is null)
        {
            r.Rest = Theme.P.Pane;
            r.Background = r.Rest;
            return r;
        }
        r.OwnLook = on =>
        {
            r.Background = on ? Theme.P.PaneOn : Theme.P.Pane;
            foreach (var el in toned ?? [r.Cells]) SelectedTone.Set(el, on);
            chosen(on);
        };
        r.OwnLook(false);
        return r;
    }

    /// The line round a card or a sheet of rows, chosen or not.
    public static void Outline(SmoothBorder sheet)
    {
        sheet.BorderThickness = new Thickness(1);
        sheet.BorderBrush = Theme.P.Rule;
    }

    /// The row's one cell, over its whole width: a card lays out its own content.
    public static void Fill(Row r, FrameworkElement content)
    {
        r.Cells.ColumnDefinitions[0].Width = new GridLength(0);
        r.Add(content, new GridLength(1, GridUnitType.Star));
    }

    /// A name over a small line about it, as on a card.
    public static StackPanel Words(TextBlock name, FrameworkElement about, double between = 0)
    {
        about.Margin = new Thickness(0, between, 0, 0);
        var both = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        both.Children.Add(name);
        both.Children.Add(about);
        return both;
    }
}
