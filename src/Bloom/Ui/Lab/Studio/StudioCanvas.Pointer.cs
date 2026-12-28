using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// The pointer on the lab's canvas: the wheel zooms where it is; the middle button, a drag with space held, the hand
/// tool or a drag that starts on nothing movable pans; a click asks for what is under it; the chosen thing's frame is
/// moved and sized by its handles where it can be; the eyedropper reads the colour under it; a double click fits. With
/// the select tool a press on an artboard's own control is that control's.
internal sealed partial class StudioCanvas
{
    private const double WheelStep = 1.0015, DragStart = 3, HandleReach = 8, LeastSide = 1;

    private enum Doing
    {
        Nothing,
        Pressed,
        Panning,
        Moving,
        Sizing,
    }

    private StudioTool tool;
    private Doing doing;
    private Point pressed, last;
    private Rect areaBefore;
    private int handle = -1;
    private Point? pointer;

    /// The chosen thing or the artboard a click landed on (the spot's key, or null for the board itself; both null: the
    /// empty canvas).
    public event Action<StudioBoard?, string?>? Picked;

    /// The chosen frame moved or sized by hand: its new place in the board's own units; `done` when it was let go.
    public event Action<StudioSelection, bool>? Dragged;

    /// The eyedropper's colour, "#RRGGBB".
    public event Action<string>? ColourPicked;

    public StudioTool Tool
    {
        get => tool;
        set
        {
            tool = value;
            pointer = null;
            Aim(null);
            InvalidateVisual();
        }
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        ZoomAt(e.GetPosition(this), view.Zoom * Math.Pow(WheelStep, e.Delta));
        e.Handled = true;
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.ChangedButton is not (MouseButton.Left or MouseButton.Middle) || doing != Doing.Nothing) return;
        Focus();
        if (e.ChangedButton == MouseButton.Left && tool == StudioTool.Select && !SpaceHeld && !ReferenceEquals(e.OriginalSource, this))
        {
            e.Handled = true; // on an artboard's own control, which takes the release: the mouse is not captured from it
            return;
        }
        pressed = last = e.GetPosition(this);
        if (e.ChangedButton == MouseButton.Left && e.ClickCount == 2 && tool != StudioTool.Eyedropper)
        {
            Fit();
            e.Handled = true;
            return;
        }
        if (e.ChangedButton == MouseButton.Middle || tool == StudioTool.Hand || SpaceHeld) doing = Doing.Panning;
        else if (tool == StudioTool.Select && selection is { Movable: true } s && (handle = HandleAt(pressed)) >= 0)
        {
            doing = Doing.Sizing;
            areaBefore = s.Area;
        }
        else doing = Doing.Pressed;
        CaptureMouse();
        Aim(pressed);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var at = e.GetPosition(this);
        if (doing == Doing.Pressed && (at - pressed).Length > DragStart && tool == StudioTool.Select)
        {
            if (selection is { Movable: true } s && OnScreen(s.Board, s.Area).Contains(pressed))
            {
                doing = Doing.Moving;
                areaBefore = s.Area;
            }
            else doing = Doing.Panning;
        }
        switch (doing)
        {
            case Doing.Panning:
                view.PanX += at.X - last.X;
                view.PanY += at.Y - last.Y;
                touched = true;
                Changed();
                break;
            case Doing.Moving or Doing.Sizing when selection is { } s:
                Drag(s, at, false);
                break;
            case Doing.Nothing or Doing.Pressed when tool == StudioTool.Eyedropper:
                pointer = at;
                InvalidateVisual();
                break;
        }
        last = at;
        Aim(at);
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (doing == Doing.Nothing) return;
        var was = doing;
        doing = Doing.Nothing;
        ReleaseMouseCapture();
        var at = e.GetPosition(this);
        e.Handled = true;
        if (was is Doing.Moving or Doing.Sizing && selection is { } s) Drag(s, at, true);
        else if (was == Doing.Pressed && e.ChangedButton == MouseButton.Left) Click(at);
        Aim(at);
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        doing = Doing.Nothing;
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (pointer is null) return;
        pointer = null;
        InvalidateVisual();
    }

    /// Space held pans, unless words are being typed.
    private static bool SpaceHeld => Keyboard.IsKeyDown(Key.Space) && Keyboard.FocusedElement is not TextBox;

    private void Click(Point at)
    {
        if (tool == StudioTool.Eyedropper)
        {
            if (ColourAt(at) is { } hex) ColourPicked?.Invoke(hex);
            return;
        }
        if (BoardAt(at) is not { } board)
        {
            Picked?.Invoke(null, null);
            return;
        }
        string? key = null;
        for (int i = board.Spots.Count - 1; i >= 0 && key is null; i--)
            if (OnScreen(board, board.Spots[i].Area).Contains(at)) key = board.Spots[i].Key;
        Picked?.Invoke(board, key);
    }

    private StudioBoard? BoardAt(Point at)
    {
        for (int i = boards.Count - 1; i >= 0; i--)
            if (boards[i].Content is null && view.WorldToScreen(boards[i].Place).Contains(at)) return boards[i];
        return null;
    }

    private string? ColourAt(Point at)
    {
        if (BoardAt(at) is not { Picture: { } picture } board) return null;
        var r = view.WorldToScreen(board.Place);
        return picture.ColourAt(new Point((at.X - r.X) / r.Width, (at.Y - r.Y) / r.Height));
    }

    private int HandleAt(Point at)
    {
        if (selection is not { Movable: true } s) return -1;
        var points = HandlePoints(OnScreen(s.Board, s.Area));
        for (int i = 0; i < points.Length; i++)
            if (Math.Abs(points[i].X - at.X) <= HandleReach && Math.Abs(points[i].Y - at.Y) <= HandleReach) return i;
        return -1;
    }

    /// The frame moved with the pointer or sized by the handle held, kept on its artboard.
    private void Drag(StudioSelection s, Point at, bool done)
    {
        double k = view.Zoom * s.Board.Scale;
        selection = s with { Area = Moved(areaBefore, handle, (at.X - pressed.X) / k, (at.Y - pressed.Y) / k, s.Board.Width, s.Board.Height) };
        if (done) handle = -1;
        Changed();
        Dragged?.Invoke(selection, done);
    }

    /// `was` moved by `dx`, `dy` (`handle` -1), or the sides a handle holds (by HandlePoints' order), on an artboard
    /// `wide` × `tall` large. A side is made no shorter than LeastSide, or than it was where it was shorter already.
    internal static Rect Moved(Rect was, int handle, double dx, double dy, double wide, double tall)
    {
        double left = was.Left, top = was.Top, right = was.Right, bottom = was.Bottom;
        if (handle < 0)
        {
            dx = Math.Clamp(dx, -left, Math.Max(-left, wide - right));
            dy = Math.Clamp(dy, -top, Math.Max(-top, tall - bottom));
            (left, right, top, bottom) = (left + dx, right + dx, top + dy, bottom + dy);
        }
        else
        {
            double leastWide = Math.Min(LeastSide, was.Width), leastTall = Math.Min(LeastSide, was.Height);
            // the artboard's edge comes last: rounding can put the least side a hair past it
            if (handle is 0 or 3 or 5) left = Math.Max(0, Math.Min(left + dx, right - leastWide));
            if (handle is 2 or 4 or 7) right = Math.Min(wide, Math.Max(right + dx, left + leastWide));
            if (handle is 0 or 1 or 2) top = Math.Max(0, Math.Min(top + dy, bottom - leastTall));
            if (handle is 5 or 6 or 7) bottom = Math.Min(tall, Math.Max(bottom + dy, top + leastTall));
        }
        return new Rect(new Point(left, top), new Point(right, bottom));
    }

    /// The pointer's shape for what a press would do there.
    private void Aim(Point? at) => Cursor = tool switch
    {
        _ when doing == Doing.Panning => Cursors.ScrollAll,
        StudioTool.Hand => Cursors.Hand,
        StudioTool.Eyedropper => Cursors.Cross,
        _ when at is { } p && HandleAt(p) is var h and >= 0 => h switch
        {
            0 or 7 => Cursors.SizeNWSE,
            2 or 5 => Cursors.SizeNESW,
            1 or 6 => Cursors.SizeNS,
            _ => Cursors.SizeWE,
        },
        _ when at is { } p && selection is { Movable: true } s && OnScreen(s.Board, s.Area).Contains(p) => Cursors.SizeAll,
        _ => Cursors.Arrow,
    };

    /// The eyedropper's colour and code beside the pointer.
    private void DrawPointer(DrawingContext dc, double dpi)
    {
        const double Side = 18, Pad = 6, Off = 16;
        if (tool != StudioTool.Eyedropper || pointer is not { } at || ColourAt(at) is not { } hex || Core.ColorBook.Parse(hex) is not { } colour) return;
        var words = StudioPen.Words(hex, 12, Theme.P.Text, FontWeights.SemiBold, dpi);
        var plate = new Rect(at.X + Off, at.Y + Off, Side + words.Width + 3 * Pad, Side + 2 * Pad);
        if (plate.Right > ActualWidth) plate.X = at.X - Off - plate.Width;
        if (plate.Bottom > ActualHeight) plate.Y = at.Y - Off - plate.Height;
        dc.DrawRoundedRectangle(StudioInk.Still(Theme.P.Solid), StudioPen.Line(Theme.P.EdgeStrong, 1, false), plate, 7, 7);
        dc.DrawRoundedRectangle(new SolidColorBrush(colour), null, new Rect(plate.X + Pad, plate.Y + Pad, Side, Side), 4, 4);
        dc.DrawText(words, new Point(plate.X + Side + 2 * Pad, plate.Y + (plate.Height - words.Height) / 2));
    }
}
