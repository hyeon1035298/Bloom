using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Bloom.Native;

namespace Bloom.Ocr;

/// One monitor of a pick (PickBoard): its part of the frozen desktop, dimmed but for the area or the lit window, the
/// frame round it with its label and handles, the hint, and on the monitor that has the picked area the drawing
/// (DrawLayer). It tells the board what the pointer does and draws what the board says, only when that is something else
/// on this monitor.
internal sealed class AreaView : Grid
{
    /// What this overlay shows: the lit or picked area, if it reaches this monitor, whether the label and the hint are
    /// here, and what the label calls it.
    private readonly record struct Look(ScreenRect? Area, AreaStage Stage, bool Labelled, bool Hinted, string Name);

    /// Makes the drawing on `sel` over `canvas` (DIPs, in a `room` this large), its bar off the boxes given.
    public delegate DrawLayer StartDrawing(Canvas canvas, Rect sel, Size room, IReadOnlyList<Rect> keepOff);

    private readonly PickBoard board;
    private readonly ScreenRect mon, work;
    private readonly Rect? island;
    private readonly string hint;
    private readonly StartDrawing? startDrawing;
    private readonly Canvas canvas = new();
    // the dimmed screen around the area: four bands sized in place as the area changes (DimBands), not a path made
    // anew for every move of the mouse
    private readonly Rectangle[] bands = new Rectangle[4];
    private readonly Rectangle frame;
    private readonly AreaLabel label = new() { Visibility = Visibility.Collapsed };
    private readonly AreaHandles handles = new() { Visibility = Visibility.Collapsed };
    private readonly AreaTip tip = new();
    private DrawLayer? drawing;
    private Look shown;

    /// `mon` is this monitor, `origin` where the frozen `desktop` begins; the hint keeps inside `work` (the monitor's work
    /// area: off the taskbar's picture) and off `island`. All physical pixels.
    public AreaView(BitmapSource desktop, ScreenRect mon, Point origin, PickBoard board, string hint, DrawTheme theme, StartDrawing? startDrawing = null,
        ScreenRect? work = null, Rect? island = null)
    {
        (this.board, this.mon, this.hint, this.startDrawing) = (board, mon, hint, startDrawing);
        (this.work, this.island) = (work ?? mon, island);
        Cursor = Free;
        Children.Add(ScreenGrab.Frozen(desktop, new Int32Rect(mon.X - (int)origin.X, mon.Y - (int)origin.Y, mon.Width, mon.Height)));
        var dim = new Canvas();
        // on whole pixels, so no seam shows where two bands meet; the area's own edge is under the frame's line
        RenderOptions.SetEdgeMode(dim, EdgeMode.Aliased);
        for (int i = 0; i < bands.Length; i++) dim.Children.Add(bands[i] = new Rectangle { Fill = DrawTheme.Shade });
        frame = new Rectangle { Stroke = DrawTheme.Brush(theme.Accent), StrokeThickness = 1.5, Visibility = Visibility.Collapsed };
        canvas.Children.Add(dim);
        canvas.Children.Add(frame);
        canvas.Children.Add(label);
        canvas.Children.Add(handles);
        canvas.Children.Add(tip);
        Panel.SetZIndex(handles, 1); // over the ink, under the bar
        Panel.SetZIndex(tip, 1);
        Children.Add(canvas);

        board.Changed += Follow;
        Loaded += (_, _) => Draw();
        SizeChanged += (_, _) => Draw();
        handles.MouseLeftButtonDown += (_, e) =>
        {
            var p = Pointer();
            board.Grab(handles.GripAt(e.GetPosition(handles)), p.X, p.Y);
            Hold(e);
        };
        MouseLeftButtonDown += (_, e) =>
        {
            var p = Pointer();
            if (board.Press(p.X, p.Y)) Hold(e);
        };
        MouseMove += (_, e) =>
        {
            var p = Pointer();
            if (board.Held && e.LeftButton == MouseButtonState.Released) board.Release(p.X, p.Y); // it came up while the mouse was not ours
            else board.Move(p.X, p.Y);
            if (IsMouseCaptured) Cursor = board.Stage == AreaStage.Resizing ? AreaHandles.CursorOf(board.Grip) : Cursors.Cross;
        };
        MouseLeftButtonUp += (_, _) =>
        {
            if (!IsMouseCaptured) return;
            ReleaseMouseCapture();
            Cursor = Free;
            var p = Pointer();
            board.Release(p.X, p.Y);
        };
        Follow();
    }

    /// Off the area: a drag picks one, unless it stays where it is.
    private Cursor Free => board.Fixed ? Cursors.Arrow : Cursors.Cross;

    private void Hold(MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (board.Held) CaptureMouse();
    }

    /// The pointer in physical pixels: off this overlay (on a monitor with another scale) its DIPs don't map back.
    private static Win32.POINT Pointer()
    {
        Win32.GetCursorPos(out var p);
        return p;
    }

    private double Scale => VisualTreeHelper.GetDpi(this).DpiScaleX;

    private Size Room => new(ActualWidth, ActualHeight);

    private Rect? Local(Rect? r) => r is { } x ? new Rect((x.X - mon.X) / Scale, (x.Y - mon.Y) / Scale, x.Width / Scale, x.Height / Scale) : null;

    private bool Choosing => shown.Stage is AreaStage.Choosing or AreaStage.Pressed;

    private void Follow()
    {
        bool choosing = board.Stage is AreaStage.Choosing or AreaStage.Pressed;
        // an area that keeps off this monitor is none here: only the overlays it reaches are drawn again as it moves
        var area = choosing ? board.Lit?.Box : board.Area;
        var here = area is { } a && AreaMath.Reaches(a, mon) ? area : null;
        bool labelled = here is { } h && board.LabelMonitor(h) == mon;
        bool hinted = board.Stage == AreaStage.Choosing || (board.Stage == AreaStage.Settled && !board.Known && !board.Fixed && board.Host == mon);
        var now = new Look(here, board.Stage, labelled, hinted, labelled && choosing ? board.Name : "");
        if (now == shown) return;
        shown = now;
        Draw();
    }

    private static void Band(Rectangle band, Rect at)
    {
        Canvas.SetLeft(band, at.X);
        Canvas.SetTop(band, at.Y);
        band.Width = at.Width;
        band.Height = at.Height;
    }

    /// What is shown, this monitor's part of it (the overlay clips the rest).
    private void Draw()
    {
        var room = Room;
        if (room.Width == 0) return; // not laid out yet: Loaded draws it
        var area = shown.Area is { Width: > 0 } p ? AreaMath.ToLocal(p, mon, Scale) : Rect.Empty;
        var (above, below, left, right) = AreaMath.DimBands(room, area);
        Band(bands[0], above);
        Band(bands[1], below);
        Band(bands[2], left);
        Band(bands[3], right);
        frame.Visibility = area.IsEmpty ? Visibility.Collapsed : Visibility.Visible;
        if (!area.IsEmpty)
        {
            Canvas.SetLeft(frame, area.X);
            Canvas.SetTop(frame, area.Y);
            (frame.Width, frame.Height) = (area.Width, area.Height);
        }
        label.Visibility = shown.Labelled && !area.IsEmpty ? Visibility.Visible : Visibility.Collapsed;
        if (label.Visibility == Visibility.Visible)
        {
            label.Say(shown.Area!.Value, Choosing ? board.Lit : null, shown.Name);
            label.Place(area, room, within: Choosing);
        }
        bool pulled = shown.Stage is AreaStage.Resizing or AreaStage.Settled && !board.Fixed;
        handles.Visibility = pulled && !area.IsEmpty ? Visibility.Visible : Visibility.Collapsed;
        (handles.Width, handles.Height) = (room.Width, room.Height);
        handles.Show(pulled ? area : Rect.Empty);
        DrawOn(area, room);
        Hint(area, room);
    }

    /// The drawing follows its area; made on the monitor that has the area once it is picked, and gone from the one it
    /// left.
    private void DrawOn(Rect area, Size room)
    {
        bool settled = shown.Stage == AreaStage.Settled;
        IReadOnlyList<Rect> keepOff = Local(island) is { } box ? [box] : [];
        if (settled && board.Host != mon && drawing is { } left)
        {
            left.Remove();
            if (ReferenceEquals(board.Drawing, left)) board.Drawing = null;
            drawing = null;
        }
        if (drawing is { } d)
        {
            d.Follow(area.IsEmpty ? new Rect(-1, -1, 0, 0) : area, room, keepOff, settled);
            return;
        }
        if (!settled || board.Host != mon || startDrawing is null || area.IsEmpty) return;
        drawing = startDrawing(canvas, area, room, keepOff);
        drawing.Used += board.Know;
        board.Drawing = drawing;
    }

    private void Hint(Rect area, Size room)
    {
        if (!shown.Hinted)
        {
            tip.Visibility = Visibility.Collapsed;
            return;
        }
        var taken = new List<Rect>();
        if (shown.Stage == AreaStage.Settled)
        {
            tip.Say(Tr("모서리를 끌면 크기 조절, 바깥을 끌면 새로 고르기", "Drag a corner to resize, drag outside to pick again"), "");
            taken.Add(area);
            if (drawing is { } d) taken.Add(d.Bar);
            if (label.Visibility == Visibility.Visible) taken.Add(new Rect(Canvas.GetLeft(label), Canvas.GetTop(label), label.DesiredSize.Width, label.DesiredSize.Height));
        }
        else tip.Say(hint, Tr("Esc 취소", "Esc to cancel"));
        tip.Place(room, AreaMath.ToLocal(work, mon, Scale), Local(island), taken);
    }
}
