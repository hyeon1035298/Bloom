using System;
using System.Collections.Generic;
using System.Windows.Media;

namespace Bloom.Search;

/// What the colour view's stage (Ui\ColorStage.cs) shows for the row selected: a colour, or a gradient through its stops
/// with the view's own colour marked where it is one of them.
internal sealed class ColorShow
{
    /// The words over the stage: "입력한 색" or "찍은 색" for the view's colour, a gradient's name, "최근 색".
    public string Label = "";

    /// One colour, or a gradient's stops (evenly spaced, as ColorBook.Brush and ColorBook.Css lay them).
    public IReadOnlyList<Color> Stops = Array.Empty<Color>();

    /// The view's own colour and its words ("입력한 색" or "찍은 색"): the stop that is it gets the mark.
    public Color? Own;
    public string? OwnLabel;

    /// A colour's previous one (ColorBook.Before): the stage shows their contrast too. Null: none, or a gradient.
    public Color? Previous;

    public bool Gradient => Stops.Count > 1;
}
