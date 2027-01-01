using System;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// What a block of the home shows under its head in the place it has (Search\Section.Lay): a `Card`, or `Rows` of its items,
/// which the keys go through, `Into` a panel of its own where they stand otherwise than one under another.
/// A card gets the room of the block's words (HomeSpot.Inner, Body) and fills it. A panel of rows gets RowSide more on both
/// sides, as a row's plane goes past its words; the rows come to it without a margin.
internal readonly record struct HomeBody(FrameworkElement? Card, int Rows, Panel? Into)
{
    /// The card has the whole plate, from edge to edge: a picture, a key.
    public bool Whole { get; private init; }

    /// The block's head is not drawn over it: in the least height it has, what it shows says itself what it is.
    public bool Headless { get; init; }

    /// What stands at the end of the head in this place instead of what the block has there everywhere (Section.Choice).
    public Func<FrameworkElement>? Choice { get; init; }

    /// What lies on the whole plate under the head and all else, as a tone on a part of it; null: nothing.
    public FrameworkElement? Under { get; init; }

    public static HomeBody Of(FrameworkElement card) => new(card, 0, null);

    public static HomeBody Filling(FrameworkElement card) => Of(card) with { Whole = true };

    public static HomeBody Of(int rows, Panel? into = null) => new(null, rows, into);

    /// Rows that have the whole plate: a part that is one row, or keys beside each other.
    public static HomeBody Filling(int rows, Panel into) => Of(rows, into) with { Whole = true };
}
