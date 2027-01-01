using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ocr;

/// The eight handles of a picked area, angles at its corners and short bars in the middle of its edges, over a whole
/// overlay. The pointer finds it only in the band around the area's edges, where it shows which way they go; all the rest
/// belongs to what lies under it.
internal sealed class AreaHandles : FrameworkElement
{
    // DIPs: how long and thick a handle is, how far it stands out of the area, its corner
    private const double Long = 18, Thick = 5, Out = 3, Round = 2;

    /// The hairline round a handle, drawn half under it.
    private static readonly Pen Edge = Hairline();

    /// The angle at the top left corner, its outer corner at (0, 0), and the bar on a level edge; the others are these,
    /// mirrored or turned.
    private static readonly Geometry Angle = Join(new Rect(0, 0, Long, Thick), new Rect(0, 0, Thick, Long)), Bar = Join(new Rect(-Long / 2, 0, Long, Thick));

    private Rect area = Rect.Empty;

    /// The handles of `at` (DIPs); none for Rect.Empty.
    public void Show(Rect at)
    {
        if (area == at) return;
        area = at;
        InvalidateVisual();
    }

    /// What a press at `at` takes hold of: the band follows the handles as they are drawn.
    public AreaGrip GripAt(Point at) => AreaMath.GripAt(Stand, at);

    /// The area the handles stand round: an edge that is the screen's own is moved inside for them, or only a line of them
    /// would show.
    private Rect Stand
    {
        get
        {
            if (area.IsEmpty) return area;
            double left = Inside(area.Left, 0, 1), right = Inside(area.Right, ActualWidth, -1), top = Inside(area.Top, 0, 1), bottom = Inside(area.Bottom, ActualHeight, -1);
            return new Rect(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (area.IsEmpty) return;
        var stand = Stand;
        double left = stand.Left, right = stand.Right, top = stand.Top, bottom = stand.Bottom;
        // an area too small for a bar between its corners has the corners alone
        if (right - left >= 4 * Long)
        {
            Draw(dc, Bar, (left + right) / 2, top - Out, 1, 1);
            Draw(dc, Bar, (left + right) / 2, bottom + Out, 1, -1);
        }
        if (bottom - top >= 4 * Long)
        {
            Draw(dc, Bar, left - Out, (top + bottom) / 2, 1, 1, true);
            Draw(dc, Bar, right + Out, (top + bottom) / 2, -1, 1, true);
        }
        Draw(dc, Angle, left - Out, top - Out, 1, 1);
        Draw(dc, Angle, right + Out, top - Out, -1, 1);
        Draw(dc, Angle, left - Out, bottom + Out, 1, -1);
        Draw(dc, Angle, right + Out, bottom + Out, -1, -1);
    }

    private static double Inside(double edge, double screen, int inward) => Math.Abs(edge - screen) < Out + 1 ? screen + (Out + 1) * inward : edge;

    /// `shape` at (x, y), mirrored by the signs of `sx` and `sy`; `upright`: the level bar turned, its length down the edge.
    private static void Draw(DrawingContext dc, Geometry shape, double x, double y, int sx, int sy, bool upright = false)
    {
        dc.PushTransform(new MatrixTransform(upright ? new Matrix(0, sy, sx, 0, x, y) : new Matrix(sx, 0, 0, sy, x, y)));
        dc.DrawGeometry(null, Edge, shape);
        dc.DrawGeometry(DrawTheme.Handle, null, shape);
        dc.Pop();
    }

    private static Geometry Join(params Rect[] parts)
    {
        Geometry whole = Geometry.Empty;
        foreach (var part in parts) whole = Geometry.Combine(whole, new RectangleGeometry(part, Round, Round), GeometryCombineMode.Union, null, 0.01, ToleranceType.Absolute);
        whole.Freeze();
        return whole;
    }

    private static Pen Hairline()
    {
        var pen = new Pen(DrawTheme.HandleEdge, 2) { LineJoin = PenLineJoin.Round };
        pen.Freeze();
        return pen;
    }

    protected override HitTestResult? HitTestCore(PointHitTestParameters hit) =>
        GripAt(hit.HitPoint) == AreaGrip.None ? null : new PointHitTestResult(this, hit.HitPoint);

    protected override void OnQueryCursor(QueryCursorEventArgs e)
    {
        e.Cursor = CursorOf(GripAt(e.GetPosition(this)));
        e.Handled = true;
    }

    /// The cursor that shows which way these sides go.
    public static Cursor CursorOf(AreaGrip grip) => grip switch
    {
        AreaGrip.Left or AreaGrip.Right => Cursors.SizeWE,
        AreaGrip.Top or AreaGrip.Bottom => Cursors.SizeNS,
        AreaGrip.Left | AreaGrip.Top or AreaGrip.Right | AreaGrip.Bottom => Cursors.SizeNWSE,
        AreaGrip.Right | AreaGrip.Top or AreaGrip.Left | AreaGrip.Bottom => Cursors.SizeNESW,
        _ => Cursors.Cross,
    };
}
