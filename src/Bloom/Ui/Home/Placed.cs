using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// What a home block shows in a place whose size is known as it is made (HomeSpot), `wide` by `high`: every part gets its own
/// place once, by the block's measures, and nothing is worked out again as it is drawn. Lines of words go by their middle, so
/// that those of two sizes beside each other stand on one line.
internal sealed class Placed(double wide, double high) : Panel
{
    private enum From
    {
        Corner,
        Start,
        End,
    }

    private readonly record struct Place(UIElement Part, From From, double X, double Y, Size Room);

    private readonly List<Place> places = [];

    /// `part` in a box of its own, by its upper left corner.
    public T Put<T>(T part, double x, double y, double wide, double high) where T : UIElement => Add(part, From.Corner, x, y, wide, high);

    /// `part` from `x` on with its middle at `middle`, as wide as it is and `most` at the most.
    public T Line<T>(T part, double x, double middle, double most = double.PositiveInfinity) where T : UIElement => Add(part, From.Start, x, middle, most, double.PositiveInfinity);

    /// The same, ending at `right`.
    public T End<T>(T part, double right, double middle, double most = double.PositiveInfinity) where T : UIElement => Add(part, From.End, right, middle, most, double.PositiveInfinity);

    /// Where `part` goes, as wide as it may get there; a line of words has no height of its own.
    public Rect RoomOf(UIElement part)
    {
        var (_, from, x, y, room) = places.Find(p => p.Part == part);
        return from == From.Corner ? new(new Point(x, y), room) : new(from == From.End ? x - room.Width : x, y, room.Width, 0);
    }

    public void Take(UIElement part)
    {
        places.RemoveAll(p => p.Part == part);
        Children.Remove(part);
    }

    private T Add<T>(T part, From from, double x, double y, double wide, double high) where T : UIElement
    {
        places.Add(new(part, from, x, y, new Size(Math.Max(0, wide), Math.Max(0, high))));
        Children.Add(part);
        return part;
    }

    protected override Size MeasureOverride(Size available)
    {
        foreach (var p in places) p.Part.Measure(p.Room);
        return new Size(Math.Max(0, wide), Math.Max(0, high));
    }

    protected override Size ArrangeOverride(Size final)
    {
        foreach (var (part, from, x, y, room) in places)
        {
            var at = from == From.Corner ? room : part.DesiredSize;
            part.Arrange(new Rect(from == From.End ? x - at.Width : x, from == From.Corner ? y : y - at.Height / 2, at.Width, at.Height));
        }
        return final;
    }
}
