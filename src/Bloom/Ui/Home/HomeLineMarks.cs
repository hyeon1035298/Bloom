using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Bloom.Ui;

/// What is seen of the gaps while the home is edited: round the blocks a gap would change their outline, on it a handle, or a ring
/// where gaps cross, and the guide where a pulled one lies in line with another block. It takes no pointer.
internal sealed class HomeLineMarks : FrameworkElement
{
    /// The marks of a gap under the pointer come in so fast.
    private const int ComeMs = 120;

    /// A handle, along the gap and across it, and the half of a ring.
    private const double LevelLong = 30, UprightLong = 26, Thick = 3, Ring = 4, GuideThick = 1.5;

    private static readonly Marks None = new([], null, null, null);
    private Marks marks = None;

    /// A gap's middle, which way it runs, or that it is a crossing.
    internal enum Grip { Level, Upright, Crossing }

    /// `At`: the middle of what is pointed at or pulled. `Guide`: a line from one point to another.
    internal sealed record Marks(IReadOnlyList<(Rect Box, CornerRadius Corners)> Blocks, Grip? Kind, Point? At, (Point From, Point To)? Guide)
    {
        public bool Same(Marks other) => Kind == other.Kind && At == other.At && Guide == other.Guide && Blocks.SequenceEqual(other.Blocks);
    }

    public HomeLineMarks() => IsHitTestVisible = false;

    /// QA and tests.
    public Marks ShownForQa => marks;

    public void Show(Marks? next)
    {
        next ??= None;
        if (marks.Same(next)) return;
        marks = next;
        InvalidateVisual();
    }

    /// Under a pointer that stayed they fade in, in the hand they are there at once.
    public void Come(bool slowly) => BeginAnimation(OpacityProperty,
        slowly && Motion.Fades ? Motion.Paced(new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(ComeMs))) : null);

    protected override void OnRender(DrawingContext dc)
    {
        if (marks == None) return;
        var line = HomeOutline.LitLine;
        foreach (var (box, corners) in marks.Blocks) dc.DrawGeometry(null, line, SmoothBorder.Shape(box, corners));
        if (marks.Guide is var (from, to))
        {
            var thick = from.X == to.X ? new Vector(GuideThick / 2, 0) : new Vector(0, GuideThick / 2);
            dc.DrawRectangle(line.Brush, null, new Rect(from - thick, to + thick));
            DrawRing(dc, from);
            DrawRing(dc, to);
        }
        if (marks.At is not { } at) return;
        if (marks.Kind == Grip.Crossing) DrawRing(dc, at);
        else DrawHandle(dc, at, marks.Kind == Grip.Upright, Theme.P.Accent);
    }

    /// The handle on a gap or on an edge.
    public static void DrawHandle(DrawingContext dc, Point middle, bool upright, Brush ink)
    {
        var half = upright ? new Vector(Thick / 2, UprightLong / 2) : new Vector(LevelLong / 2, Thick / 2);
        dc.DrawRoundedRectangle(ink, null, new Rect(middle - half, middle + half), Thick / 2, Thick / 2);
    }

    private static void DrawRing(DrawingContext dc, Point at) =>
        dc.DrawEllipse(new SolidColorBrush(Theme.P.Card.Color with { A = 255 }), new Pen(Theme.P.Accent, 1), at, Ring, Ring);
}
