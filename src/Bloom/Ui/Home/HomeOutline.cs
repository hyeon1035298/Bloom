using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// The chosen block's edges, corners and alignment guide. Only the handles take the pointer.
internal sealed class HomeOutline : FrameworkElement
{
    private const double Line = 1.5;

    /// The handles: along their edge and across it.
    private const double LowLong = 26, SideLong = 26, Thick = 4;

    /// How far from an edge's line the mouse still takes it.
    private const double Reach = 8;

    /// The accent in the line, softer than on what is pressed, and in the ring.
    private const byte LineAlpha = 158;

    private Rect box = Rect.Empty;
    private CornerRadius corners;
    private bool low, side, top;
    private (HomeEdge Edge, Point From, bool Moved)? drag;

    /// An edge was pressed and moved: which, and how far from where it was pressed.
    public event Action<HomeEdge, Vector>? Dragged;

    /// It was let go after a drag; false: the mouse was lost, or the drag taken back (Stop).
    public event Action<HomeEdge, bool>? Done;
    public event Action? Reset;

    /// Whether an edge is held by the mouse.
    public bool Dragging => drag is not null;

    /// Round `box` (Rect.Empty: nothing is chosen), with a handle on its lower and right edge where the block's height or
    /// its width can change.
    public void Show(Rect box, CornerRadius corners, bool low, bool side, bool top = false)
    {
        if ((this.box, this.corners, this.low, this.side, this.top) == (box, corners, low, side, top)) return;
        (this.box, this.corners, this.low, this.side, this.top) = (box, corners, low, side, top);
        InvalidateVisual();
    }

    /// Where the lower edge under the mouse has come level with the end of another block: a thin line across both, from left
    /// to right; null: nowhere.
    public IReadOnlyList<Point> Rings { get; set; } = [];

    public Rect? Level
    {
        get;
        set
        {
            if (value == field) return;
            field = value;
            InvalidateVisual();
        }
    }

    /// QA and tests: what it lies round, and which edges can be dragged.
    public (Rect Box, bool Low, bool Side) ShownForQa => (box, low, side);

    /// The drag under way ends as if it had not been.
    public void Stop()
    {
        if (drag is null) return;
        End(false);
        ReleaseMouseCapture();
    }

    /// Which edge is at `p`.
    public HomeEdge EdgeAt(Point p, bool touch = false)
    {
        if (box.IsEmpty) return HomeEdge.None;
        bool corner = Math.Min(Math.Abs(p.X - box.Left), Math.Abs(p.X - box.Right)) <= 10
            && Math.Min(Math.Abs(p.Y - box.Top), Math.Abs(p.Y - box.Bottom)) <= 10;
        double reach = touch || AreAnyTouchesOver ? 22 : corner ? 10 : Reach;
        if (!Rect.Inflate(box, reach, reach).Contains(p)) return HomeEdge.None;
        HomeEdge edge = HomeEdge.None;
        if (low && Math.Abs(p.Y - box.Bottom) <= reach) edge |= HomeEdge.Low;
        else if (top && Math.Abs(p.Y - box.Top) <= reach) edge |= HomeEdge.Top;
        if (side && Math.Abs(p.X - box.Right) <= reach) edge |= HomeEdge.Side;
        else if (side && Math.Abs(p.X - box.Left) <= reach) edge |= HomeEdge.Left;
        return edge;
    }

    protected override HitTestResult? HitTestCore(PointHitTestParameters at) =>
        drag is null && EdgeAt(at.HitPoint) == HomeEdge.None ? null : new PointHitTestResult(this, at.HitPoint);

    protected override void OnRender(DrawingContext dc)
    {
        if (box.IsEmpty) return;
        static Pen Of(byte alpha, double wide) => new(new SolidColorBrush(Theme.P.Accent.Color with { A = alpha }), wide);
        var line = Of(LineAlpha, Line);
        if (Level is { } level)
        {
            dc.DrawRectangle(line.Brush, null, level);
            var center = new SolidColorBrush(Theme.P.Card.Color with { A = 255 });
            var outline = new Pen(Theme.P.Accent, Line);
            foreach (var p in Rings) dc.DrawEllipse(center, outline, p, 4, 4);
        }
        var path = SmoothBorder.Shape(box, corners);
        dc.DrawGeometry(null, line, path);
        if (side)
        {
            var grip = new Pen(Theme.P.Accent, Thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            var clip = new GeometryGroup();
            void Corner(Point at, double radius, int x, int y)
            {
                double extent = Math.Min(radius + 11, Math.Min(box.Width, box.Height) / 2);
                clip.Children.Add(new RectangleGeometry(new Rect(at - new Vector(x * Thick, y * Thick), at + new Vector(x * extent, y * extent))));
            }
            if (top)
            {
                Corner(box.TopLeft, corners.TopLeft, 1, 1);
                Corner(box.TopRight, corners.TopRight, -1, 1);
            }
            if (low)
            {
                Corner(box.BottomLeft, corners.BottomLeft, 1, -1);
                Corner(box.BottomRight, corners.BottomRight, -1, -1);
            }
            dc.PushClip(clip);
            dc.DrawGeometry(null, grip, path);
            dc.Pop();
        }
        if (top) Handle(dc, new Rect(box.Left + (box.Width - LowLong) / 2, box.Top - Thick / 2, LowLong, Thick));
        if (side) Handle(dc, new Rect(box.Left - Thick / 2, box.Top + (box.Height - SideLong) / 2, Thick, SideLong));
        if (low) Handle(dc, new Rect(box.Left + (box.Width - LowLong) / 2, box.Bottom - Thick / 2, LowLong, Thick));
        if (side) Handle(dc, new Rect(box.Right - Thick / 2, box.Top + (box.Height - SideLong) / 2, Thick, SideLong));
    }

    private static void Handle(DrawingContext dc, Rect at)
    {
        dc.DrawRoundedRectangle(Theme.P.Accent, null, at, Thick / 2, Thick / 2);
    }

    protected override void OnQueryCursor(QueryCursorEventArgs e)
    {
        e.Cursor = (drag?.Edge ?? EdgeAt(e.GetPosition(this))) switch
        {
            HomeEdge.Low or HomeEdge.Top => Cursors.SizeNS,
            HomeEdge.Side or HomeEdge.Left => Cursors.SizeWE,
            HomeEdge.None => Cursors.Arrow,
            HomeEdge.Corner or HomeEdge.NorthWest => Cursors.SizeNWSE,
            _ => Cursors.SizeNESW,
        };
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        var at = e.GetPosition(this);
        if (EdgeAt(at) is not (not HomeEdge.None and var edge)) return;
        e.Handled = true; // the search line keeps the focus
        if (e.ClickCount == 2)
        {
            Reset?.Invoke();
            return;
        }
        if (CaptureMouse()) drag = (edge, at, false);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (drag is not { } d) return;
        var by = e.GetPosition(this) - d.From;
        if (!d.Moved && Math.Abs(by.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(by.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        drag = d with { Moved = true };
        Dragged?.Invoke(d.Edge, by);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (drag is null) return;
        e.Handled = true;
        End(true); // before the mouse goes: let go, it is not lost
        ReleaseMouseCapture();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        End(false);
    }

    private void End(bool kept)
    {
        if (drag is not { } d) return;
        drag = null;
        if (d.Moved) Done?.Invoke(d.Edge, kept);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    /// What is chosen, by its name (AutomationProperties.Name), told when it changes: the keyboard stays in the search line.
    public void Say(string name)
    {
        if (UIElementAutomationPeer.CreatePeerForElement(this) is Peer peer)
            peer.RaiseNotificationEvent(AutomationNotificationKind.Other, AutomationNotificationProcessing.MostRecent, name, "home-block");
    }

    private sealed class Peer(HomeOutline owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

        protected override string GetClassNameCore() => nameof(HomeOutline);
    }
}
