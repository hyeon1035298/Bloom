using System;
using System.Collections.Generic;
using System.Windows;

namespace Bloom.Ui;

/// One artboard on the canvas: its name and the faint words after it, its size in its own units (a picture's pixels),
/// where it lies, and what it shows: a picture, a control laid over its place (a drop place, a new picture's), marks
/// drawn over it, and the spots on it a click chooses.
internal sealed class StudioBoard
{
    public string Id { get; init; } = "";
    public string Name { get; set; } = "";
    public string Note { get; set; } = "";

    /// Its size in its own units; marks, spots and the chosen area are given in them.
    public double Width { get; set; }
    public double Height { get; set; }

    /// Where its corner lies on the canvas, and how many canvas units one of its own is.
    public double X { get; set; }
    public double Y { get; set; }
    public double Scale { get; set; } = 1;

    public StudioPicture? Picture { get; set; }

    /// The picture is see-through in places: squares show behind it.
    public bool Clear { get; set; }

    /// A control in its place, at the size it takes on the screen.
    public FrameworkElement? Content { get; set; }

    /// Marks over the picture.
    public Action<StudioPen>? Marks { get; set; }

    /// The places a click chooses, the one on top last.
    public List<StudioSpot> Spots { get; } = new();

    /// Its place on the canvas.
    public Rect Place => new(X, Y, Width * Scale, Height * Scale);

    /// A place in its own units as one on the canvas.
    public Rect OnCanvas(Rect own) => new(X + own.X * Scale, Y + own.Y * Scale, own.Width * Scale, own.Height * Scale);
}
