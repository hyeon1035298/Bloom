using System;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace Bloom.Ui;

/// The popup a picker's card stands in: it opens at its place with the keyboard in the card's search field, goes with the
/// anchor it belongs to or with a click outside, and tells once when it is gone.
internal sealed class PickerPopup
{
    private static PickerPopup? last; // the one opened last

    private readonly LightPopup popup = new() { OwnEsc = true };
    private readonly PickerKind kind;
    private PickerPlace? place;

    public bool IsOpen => popup.IsOpen;

    public event Action? Closed;

    public PickerPopup(PickerKind kind)
    {
        this.kind = kind;
        popup.Closed += (_, _) =>
        {
            if (place is not null) place.Anchor.Unloaded -= AnchorGone;
            place = null;
            popup.PlacementTarget = null;
            popup.Child = null;
            Closed?.Invoke();
        };
    }

    /// Whether the click being handled now, which closed a picker, goes on to the chip of a `next` one: from one picker to
    /// the other beside it is one click, while on its own chip the click only closes it.
    public static bool MovesTo(PickerKind next) => last is { } shown && ReferenceEquals(OutsidePress.Closed, shown.popup) && shown.kind != next;

    public void Open(SmoothBorder card, PickerPlace place, UIElement focus)
    {
        last = this;
        MenuCard.Open(card);
        this.place = place;
        place.Anchor.Unloaded += AnchorGone;
        Put(card);
        popup.Child = card;
        popup.PlacementTarget = place.Anchor;
        popup.Placement = PlacementMode.Relative;
        popup.IsOpen = true;
        _ = focus.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (IsOpen) Keyboard.Focus(focus);
        });
    }

    /// The open card changed its size: a card over its anchor stays on it.
    public void Refit()
    {
        if (!IsOpen || popup.Child is not SmoothBorder card) return;
        card.UpdateLayout(); // the change is inside the card, which still has its size from before
        Put(card);
    }

    private void Put(SmoothBorder card)
    {
        var spot = place!.Spot(SizeOf(card));
        popup.HorizontalOffset = spot.X;
        popup.VerticalOffset = spot.Y;
    }

    public void Close() => popup.IsOpen = false;

    /// The card's size in Bloom's own units, the room for its shadow left out (both grow with Theme.Scale, MenuCard).
    internal static Size SizeOf(SmoothBorder card)
    {
        card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double k = Theme.Scale;
        return new Size((card.DesiredSize.Width - card.Margin.Left - card.Margin.Right) / k, (card.DesiredSize.Height - card.Margin.Top - card.Margin.Bottom) / k);
    }

    private void AnchorGone(object sender, RoutedEventArgs e) => Close();
}
