using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Vector4 = System.Numerics.Vector4;

namespace Bloom.Ui;

/// The account in hand follows the pointer among those of its block, beside each other or under one another, and they make
/// room for it (RowGap does so for rows). It gets the resting place it is nearest to, so a still pointer never sends one
/// back and forth. After the home is drawn anew the new cards come from where the former ones were seen.
internal sealed class UsageGap
{
    private sealed class Seat(UsageCard card, Point at)
    {
        public readonly UsageCard Card = card;
        public readonly Point At = at;
        public readonly TranslateTransform Shift = new();
        public readonly MotionTrack Track = new();
        public Vector Goes; // from its place, to make room
        public Point Seen;
    }

    private readonly Seat[] seats;
    private readonly int from;
    private readonly double left, right, top, bottom; // of the places' corners: the card does not leave them
    private readonly double scale;

    private int to;

    /// `cards`: those that can change places, in their order.
    public UsageGap(IReadOnlyList<UsageCard> cards, UsageCard held)
    {
        seats = [.. cards.Select(c => new Seat(c, PlaceOf(c)))];
        from = to = Array.FindIndex(seats, s => s.Card == held);
        (left, right) = (seats.Min(s => s.At.X), seats.Max(s => s.At.X));
        (top, bottom) = (seats.Min(s => s.At.Y), seats.Max(s => s.At.Y));
        scale = VisualTreeHelper.GetDpi(held).DpiScaleX * Theme.Scale;
        held.Lifted = true;
    }

    public bool Moved => to != from;

    /// The accounts in the order they had, and in the one they get where it is let go now.
    public IReadOnlyList<string> Was => [.. seats.Select(s => s.Card.Says.Id)];

    public IReadOnlyList<string> Now
    {
        get
        {
            var ids = Was.ToList();
            ids.RemoveAt(from);
            ids.Insert(to, seats[from].Card.Says.Id);
            return ids;
        }
    }

    public IEnumerable<UsageCard> Cards => seats.Select(s => s.Card);

    /// The hand is `by` away from where it took the card.
    public void Follow(Vector by)
    {
        var held = seats[from];
        var at = new Point(Math.Clamp(held.At.X + by.X, left, right), Math.Clamp(held.At.Y + by.Y, top, bottom));
        Place(held, at - held.At);
        to = Enumerable.Range(0, seats.Length).MinBy(i => (seats[i].At - at).LengthSquared);
        for (int i = 0; i < seats.Length; i++)
        {
            if (i == from) continue;
            int next = i > from && i <= to ? i - 1 : i < from && i >= to ? i + 1 : i;
            var (seat, goes) = (seats[i], seats[next].At - seats[i].At);
            if (seat.Goes == goes) continue;
            seat.Goes = goes;
            var was = ShiftOf(seat.Card) - goes;
            seat.Track.Settle(seat.Card, new Vector4((float)was.X, (float)was.Y, 0, 0), rest => Place(seat, goes + new Vector(rest.X, rest.Y)));
        }
    }

    /// On whole pixels, so that its words stay sharp.
    private void Place(Seat seat, Vector shift)
    {
        (seat.Shift.X, seat.Shift.Y) = (Math.Round(shift.X * scale) / scale, Math.Round(shift.Y * scale) / scale);
        seat.Card.RenderTransform = seat.Shift;
    }

    private static Vector ShiftOf(UsageCard card) => new(card.RenderTransform.Value.OffsetX, card.RenderTransform.Value.OffsetY);

    private static Point PlaceOf(UsageCard card) => ((Placed)VisualTreeHelper.GetParent(card)).RoomOf(card).TopLeft;

    /// Nothing is held any more, and every card is in its place again.
    public void Release()
    {
        seats[from].Card.Lifted = false;
        foreach (var seat in seats)
        {
            seat.Seen = seat.At + ShiftOf(seat.Card);
            seat.Track.Stop();
            seat.Card.RenderTransform = Transform.Identity;
        }
    }

    /// `cards` move from where the accounts were last seen to their places.
    public void Land(IEnumerable<UsageCard> cards)
    {
        foreach (var card in cards)
        {
            if (Array.Find(seats, s => s.Card.Says.Id == card.Says.Id) is not { } seat) continue;
            var offset = seat.Seen - PlaceOf(card);
            if (offset.Length < 0.5) continue;
            card.RenderTransform = seat.Shift;
            seat.Track.MoveFrom(card, seat.Shift, offset);
        }
    }
}
