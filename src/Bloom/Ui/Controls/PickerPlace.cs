using System;
using System.Windows;

namespace Bloom.Ui;

/// Where a picker opens: under `Anchor` or, with `Above`, over it, its left edge `Inset` in from the anchor's or, with
/// `AtRight`, its right edge from the anchor's right one. The anchor is something that stays while the chips in it are
/// drawn anew. Every measure is in Bloom's own units, before Theme.Scale, as a popup takes its offsets from what it is placed
/// on (they grow with the anchor's scale). `SideRoom` stays between the card and the window's sides where the card is not
/// wider than the window.
internal sealed record PickerPlace(FrameworkElement Anchor, bool Above = false, bool AtRight = false, double Gap = 8, double Inset = 0, double SideRoom = 8)
{
    /// Under `row`, right edge on right edge with `chip`, one of the chips in it.
    public static PickerPlace Under(FrameworkElement row, FrameworkElement? chip, double gap) => new(row, AtRight: true, Gap: gap,
        Inset: chip is null || !chip.IsLoaded ? 0 : row.ActualWidth - chip.TranslatePoint(new Point(chip.ActualWidth, 0), row).X);

    /// The top left corner of a card `size` large, from the anchor's own.
    public Point Spot(Size size)
    {
        double x = AtRight ? Anchor.ActualWidth - Inset - size.Width : Inset;
        bool above = Above;
        if (Window.GetWindow(Anchor) is { } window)
        {
            double k = Theme.Scale;
            var at = Anchor.TranslatePoint(new Point(), window);
            double left = at.X / k, over = at.Y / k, under = window.ActualHeight / k - over - Anchor.ActualHeight;
            x = Math.Max(SideRoom - left, Math.Min(x, window.ActualWidth / k - SideRoom - left - size.Width));
            above = Above && (over >= size.Height + Gap || over >= under);
        }
        return new Point(x, above ? -Gap - size.Height : Anchor.ActualHeight + Gap);
    }
}
