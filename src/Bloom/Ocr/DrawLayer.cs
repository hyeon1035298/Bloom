using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.App;

namespace Bloom.Ocr;

using Change = (System.Windows.Ink.StrokeCollection added, System.Windows.Ink.StrokeCollection removed); // one undo step

/// 화면 캡처: ink over the picked area on the frozen screen, with the bar beside it (DrawBar), and
/// its keys (a letter per tool · colours 1–4 · Ctrl+Z / Ctrl+Y · 복사 Enter · 저장 Ctrl+S). The tool,
/// colour and size last used are kept in the settings. The ink lies on the screen, not on the area: the area can be
/// changed under it (Follow), what is outside is cut off and comes back when the area grows over it again.
internal sealed class DrawLayer
{
    internal static readonly Color[] Inks = { Color.FromRgb(0xFF, 0x4D, 0x4F), Color.FromRgb(0xFF, 0xD4, 0x3B), Color.FromRgb(0x3B, 0x82, 0xF6), Color.FromRgb(0x22, 0xC5, 0x5E) };
    private static readonly double[] PenSizes = { 2, 4, 7 }, MarkSizes = { 12, 20, 30 };

    private readonly Canvas canvas;
    private readonly BitmapSource? desktop;
    private readonly Point offset;
    private readonly bool wasCovered;
    private readonly InkCanvas ink; // as large as the overlay, seen only inside the area
    private readonly DrawBar bar;
    private readonly Action<string> done;
    private DrawPreferences preferences;
    private readonly Action<DrawPreferences> persist;
    private readonly List<Change> undo = new(), redo = new();
    private readonly List<MosaicStroke> covers = new();
    private Rect area; // the picked area in DIPs of the overlay
    private string inUse = "pen"; // the tool, or the eraser
    private bool replaying, drew;
    private Point? shapeFrom; // where the drag started
    private Stroke? shaping; // the shape being dragged, once it has moved
    private System.Windows.Shapes.Rectangle? covering; // a solid preview until the button comes up

    /// Ink over `sel` (DIPs on `canvas`, which is `room` large), and the bar beside it, off the boxes in `keepOff` (the
    /// island) where a place is clear of them. `done` gets what to do with the picture: capture (copy) · text · translate ·
    /// ask · pin · palette · save · saveas · record, or nothing to give up. `tools`: the drawing tools show from the start.
    public DrawLayer(Canvas canvas, Rect sel, Size room, Action<string> done,
        DrawPreferences? preferences = null, DrawTheme? theme = null, Action<DrawPreferences>? persist = null,
        IReadOnlyList<Rect>? keepOff = null, bool tools = false, BitmapSource? desktop = null, Point offset = default, bool wasCovered = false)
    {
        (this.canvas, this.done) = (canvas, done);
        (this.desktop, this.offset, this.wasCovered) = (desktop, offset, wasCovered);
        this.preferences = preferences ?? DrawPreferences.Capture();
        this.persist = persist ?? (p => p.Save());
        ink = new InkCanvas { Background = Brushes.Transparent };
        ink.Strokes.StrokesChanged += (_, e) => Changed(e);
        ink.MouseLeftButtonDown += (_, e) => ShapeStart(e);
        ink.MouseMove += (_, e) => ShapeMove(e);
        ink.MouseLeftButtonUp += (_, e) => ShapeEnd(e);
        ink.LostMouseCapture += (_, _) => EndDrag();
        canvas.Children.Add(ink);
        ink.Loaded += (_, _) => Take(InHand); // the pen cursor again at the scale of the monitor it is shown on

        bar = new DrawBar(canvas, this, theme ?? DrawTheme.Capture(), this.preferences.QuickSave);
        Follow(sel, room, keepOff ?? [], true);
        Take(InHand);
        if (tools || this.preferences.ToolsOpen) bar.Turn(true);
    }

    /// Something is drawn, inside the area or not.
    public bool Drawn => ink.Strokes.Count > 0;

    /// While the drag is unfinished the keyboard must not move or export the area under it.
    public bool Dragging => shapeFrom is not null;

    public bool Covered => wasCovered || covers.Count != 0;

    /// Where the bar is (DIPs), with room for its tools.
    public Rect Bar => bar.Box;

    /// The first stroke, or a press on the bar: who draws or picks what to do needs no hint any more.
    public event Action? Used;

    public void Know() => Used?.Invoke();

    /// The area is now `sel`, and the overlay `room` large: it grows to its monitor after an area laid from the start got
    /// its ink. The bar is away while the area is dragged, and beside it again once it is `settled`.
    public void Follow(Rect sel, Size room, IReadOnlyList<Rect> keepOff, bool settled)
    {
        area = sel;
        (ink.Width, ink.Height) = (room.Width, room.Height);
        var seen = Rect.Intersect(sel, new Rect(room));
        var clip = new RectangleGeometry(seen.IsEmpty ? new Rect(0, 0, 0, 0) : seen);
        clip.Freeze();
        ink.Clip = clip;
        bar.Show(settled);
        if (settled) bar.Place(sel, room, keepOff);
    }

    /// The ink and the bar gone from the overlay: the area is on another monitor now.
    public void Remove()
    {
        canvas.Children.Remove(ink);
        bar.Remove();
    }

    public void Finish(string then) => done(then);

    /// The overlay's keys while drawing (Esc and the arrow keys stay with the overlay: it cancels, and moves the area).
    public bool HandleKey(KeyEventArgs e)
    {
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        var key = Hotkeys.Pressed(e); // with the Korean IME on, P · H · E arrive as ImeProcessed
        switch (key)
        {
            case Key.Enter:
            case Key.C when ctrl:
                done("capture");
                return true;
            case Key.S when ctrl:
                done((Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? "saveas" : "save");
                return true;
            case Key.Z when ctrl:
                Undo();
                return true;
            case Key.Y when ctrl:
                Redo();
                return true;
            case Key.P when !ctrl:
                return ByKey("pen");
            case Key.H when !ctrl:
                return ByKey("mark");
            case Key.L when !ctrl:
                return ByKey("line");
            case Key.R when !ctrl:
                return ByKey("rect");
            case Key.A when !ctrl:
                return ByKey("arrow");
            case Key.M when !ctrl:
                return ByKey("mosaic");
            case Key.N when !ctrl:
                return ByKey("number");
            case Key.E when !ctrl:
                return ByKey("erase");
            case >= Key.D1 and <= Key.D4 when !ctrl:
                return ByKey(null, key - Key.D1);
            case >= Key.NumPad1 and <= Key.NumPad4 when !ctrl:
                return ByKey(null, key - Key.NumPad1);
        }
        return false;
    }

    /// A tool or a colour taken by its key: the tools show, so what is in hand is seen.
    private bool ByKey(string? tool, int color = 0)
    {
        if (tool is not null) Use(tool);
        else if (inUse != "mosaic") Pick(color, null);
        bar.Turn(true);
        return true;
    }

    public PickedArea FinishPick(ScreenRect rect, byte[] bgra, string? then) =>
        new(rect, Merge(bgra, rect.Width, rect.Height, then), then, Covered);

    /// The picked pixels, with covers burnt in before any other ink. The OCR skips that other
    /// ink, never a cover. Don't change the input: it might be a previous capture drawn on again.
    public byte[] Merge(byte[] bgra, int width, int height, string? then = null)
    {
        if (ink.Strokes.Count == 0) return bgra; // a plain capture costs nothing extra
        if (covers.Count != 0)
        {
            bgra = (byte[])bgra.Clone();
            foreach (var mask in covers) mask.Cover(bgra, width, height, area);
        }
        if (then is "text" or "translate" || ink.Strokes.Count == covers.Count) return bgra;
        // opaque screen pixels are the same bytes premultiplied, and WPF draws Pbgra32 as it is (no converted copy)
        var picture = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, bgra, width * 4);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawImage(picture, new Rect(0, 0, width, height));
            dc.PushTransform(new ScaleTransform(width / area.Width, height / area.Height));
            dc.PushTransform(new TranslateTransform(-area.X, -area.Y));
            ink.Strokes.Draw(dc);
        }
        var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        var px = covers.Count == 0 ? new byte[width * height * 4] : bgra; // reuse the private covered copy
        rtb.CopyPixels(px, width * 4, 0); // the picture is opaque, so premultiplied = straight
        return px;
    }

    /// QA: a stroke through `points` (DIPs inside the area), or a number at the first point.
    public void AddForQa(string tool, int color, params Point[] points)
    {
        Use(tool);
        Pick(color, null);
        if (tool == "number") AddNumber(points[0] + (Vector)area.TopLeft);
        else AddInside(points);
    }

    /// QA: a shape from `a` to `b` (DIPs inside the area), as if dragged.
    public void AddShapeForQa(string tool, int color, Point a, Point b)
    {
        Use(tool);
        if (tool == "mosaic")
        {
            Cover(new Rect(a + (Vector)area.TopLeft, b + (Vector)area.TopLeft));
            return;
        }
        Pick(color, null);
        AddInside(ShapePoints(tool, a, b, false, ink.DefaultDrawingAttributes.Width));
    }

    private void AddInside(Point[] points) =>
        ink.Strokes.Add(new Stroke(new StylusPointCollection(Array.ConvertAll(points, p => p + (Vector)area.TopLeft)), ink.DefaultDrawingAttributes.Clone()));

    /// QA: `tool` in hand, as its key or button picks it.
    public void UseForQa(string tool) => Use(tool);

    /// QA: the shape in hand dragged from `a` to `b` (DIPs inside the area), the button let go there or still down.
    public void DragForQa(Point a, Point b, bool let)
    {
        shapeFrom = a + (Vector)area.TopLeft;
        Pull(shapeFrom.Value, b + (Vector)area.TopLeft);
        if (let) LetGo();
    }

    /// The tool in hand, or the last drawing tool before the eraser.
    private string InHand => Marking || IsShape(preferences.Tool) ? preferences.Tool : "pen";

    /// The highlighter is in hand (its own colour and size); every other tool takes the pen's.
    private bool Marking => preferences.Tool == "mark";

    private static bool IsShape(string tool) => tool is "line" or "rect" or "arrow" or "number" or "mosaic";

    /// 그리기: the tools shown or folded, and left that way for the next capture.
    public void TurnTools()
    {
        bar.Turn(!bar.Open);
        preferences = preferences with { ToolsOpen = bar.Open };
        persist(preferences);
    }

    /// `tool` in hand, or the eraser; kept for the next capture.
    public void Use(string tool)
    {
        if (tool != "erase" && preferences.Tool != tool)
        {
            preferences = preferences with { Tool = tool };
            persist(preferences);
        }
        Take(tool);
    }

    private void Take(string tool)
    {
        inUse = tool;
        if (tool == "erase")
        {
            ink.EditingMode = InkCanvasEditingMode.EraseByStroke;
            ink.UseCustomCursor = false; // InkCanvas' own eraser cursor
            ink.Cursor = null;
        }
        else
        {
            bool mark = tool == "mark", shape = IsShape(tool);
            var (color, size) = ColorAndSize;
            double w = (mark ? MarkSizes : PenSizes)[size];
            ink.DefaultDrawingAttributes = new DrawingAttributes
            {
                Color = Inks[color],
                IsHighlighter = mark,
                StylusTip = mark ? StylusTip.Rectangle : StylusTip.Ellipse,
                Width = mark ? w * 0.4 : w,
                Height = w,
                FitToCurve = !mark && !shape, // a shape's corners stay corners
                IgnorePressure = mark,
            };
            // the shapes are dragged out by ShapeStart · ShapeMove · ShapeEnd, so the canvas leaves the mouse alone
            ink.EditingMode = shape ? InkCanvasEditingMode.None : InkCanvasEditingMode.Ink;
            // the shapes keep the cross; the pen and the highlighter show a pen in their ink, the same at every size
            ink.UseCustomCursor = true;
            ink.Cursor = shape ? Cursors.Cross : PenCursor.For(Inks[color], mark, VisualTreeHelper.GetDpi(ink).DpiScaleX);
        }
        bar.Tell();
    }

    /// The colour (0–3) and size (0–2) of the tool in hand.
    private (int color, int size) ColorAndSize =>
        (Math.Clamp(Marking ? preferences.MarkColor : preferences.PenColor, 0, Inks.Length - 1), Math.Clamp(Marking ? preferences.MarkSize : preferences.PenSize, 0, PenSizes.Length - 1));

    /// Shows on the tools what is in hand, and whether there is a step to take back or to do again.
    public void Tell(DrawTools tools)
    {
        var (color, size) = ColorAndSize;
        tools.Show(inUse, color, size);
        tools.Can(undo.Count > 0, redo.Count > 0);
    }

    /// A colour (0–3) and/or a size (0–2) for the tool in hand (the highlighter's own, else the pen's); from the eraser
    /// it goes back to that tool.
    public void Pick(int? color, int? size)
    {
        var s = preferences;
        preferences = Marking ? s with { MarkColor = color ?? s.MarkColor, MarkSize = size ?? s.MarkSize } : s with { PenColor = color ?? s.PenColor, PenSize = size ?? s.PenSize };
        persist(preferences);
        Use(InHand);
    }

    // ── shapes ───────────────────────────────────────────────────────────────────────────────────

    // Taking the last number back frees it. Erasing an earlier one leaves the others as written.
    private void AddNumber(Point at)
    {
        int last = 0;
        foreach (var stroke in ink.Strokes)
            if (stroke is StepStroke step) last = Math.Max(last, step.Number);
        ink.Strokes.Add(new StepStroke(at, ink.DefaultDrawingAttributes, last + 1));
    }

    // A number takes a click. The other shapes follow the pointer after the first few DIPs of
    // a drag, keeping one stroke and one undo step all the way to the button coming up.
    private void ShapeStart(MouseButtonEventArgs e)
    {
        if (ink.EditingMode != InkCanvasEditingMode.None) return;
        if (inUse == "number")
        {
            AddNumber(e.GetPosition(ink));
            e.Handled = true;
            return;
        }
        shapeFrom = e.GetPosition(ink);
        ink.CaptureMouse();
        e.Handled = true;
    }

    private void ShapeMove(MouseEventArgs e)
    {
        if (shapeFrom is { } a && Pull(a, e.GetPosition(ink))) e.Handled = true;
    }

    /// The shape in hand drawn from `a` to `at`. False for the first few DIPs, which are no drag yet.
    private bool Pull(Point a, Point at)
    {
        var b = new Point(Math.Clamp(at.X, area.Left, area.Right), Math.Clamp(at.Y, area.Top, area.Bottom));
        if (inUse == "mosaic")
        {
            // The drag is cheap even over a large area. Read the frozen pixels only once, on release.
            if (covering is null)
            {
                if ((b - a).Length < 3) return false;
                covering = new System.Windows.Shapes.Rectangle { Fill = DrawTheme.Chosen, IsHitTestVisible = false };
                ink.Children.Add(covering);
            }
            var box = new Rect(a, b);
            (covering.Width, covering.Height) = (box.Width, box.Height);
            InkCanvas.SetLeft(covering, box.X);
            InkCanvas.SetTop(covering, box.Y);
            return true;
        }
        var points = new StylusPointCollection(ShapePoints(inUse, a, b, (Keyboard.Modifiers & ModifierKeys.Shift) != 0, ink.DefaultDrawingAttributes.Width));
        if (shaping is null)
        {
            if ((b - a).Length < 3) return false;
            shaping = new Stroke(points, ink.DefaultDrawingAttributes.Clone());
            ink.Strokes.Add(shaping);
        }
        else shaping.StylusPoints = points;
        return true;
    }

    private void ShapeEnd(MouseButtonEventArgs e)
    {
        if (shapeFrom is null) return;
        ShapeMove(e);
        LetGo();
        ink.ReleaseMouseCapture();
        e.Handled = true;
    }

    private void LetGo()
    {
        if (covering is { } rect)
            Cover(new Rect(InkCanvas.GetLeft(rect), InkCanvas.GetTop(rect), rect.Width, rect.Height));
        EndDrag();
    }

    private void Cover(Rect box)
    {
        if (box.Width < DrawingAttributes.MinWidth || box.Height < DrawingAttributes.MinHeight) return;
        // Use the overlay that owns the selection coordinates, not the ink newly added to it.
        ink.Strokes.Add(new MosaicStroke(box, desktop, offset, VisualTreeHelper.GetDpi(canvas).DpiScaleX, undo.Count));
    }

    private void EndDrag()
    {
        if (covering is not null) ink.Children.Remove(covering);
        covering = null;
        shapeFrom = null;
        shaping = null;
    }

    /// Shift turns a line or arrow to the nearest multiple of 45°, a rectangle into a square.
    internal static Point[] ShapePoints(string tool, Point a, Point b, bool even, double width = 0)
    {
        var d = b - a;
        if (tool is "line" or "arrow")
        {
            if (even)
            {
                double step = Math.PI / 4, angle = Math.Round(Math.Atan2(d.Y, d.X) / step) * step;
                var along = new Vector(Math.Round(Math.Cos(angle), 12), Math.Round(Math.Sin(angle), 12));
                b = a + along * (d * along); // the pointer projected onto that direction
            }
            if (tool == "line" || a == b) return [a, b];
            // Return to the tip between wings so the eraser takes the whole arrow at once.
            var back = a - b;
            double wing = Math.Min(Math.Max(10, 4 * width), 0.4 * back.Length);
            back.Normalize();
            var side = new Vector(-back.Y, back.X) * (wing / 2);
            var middle = b + back * (wing * Math.Sqrt(3) / 2);
            return [a, b, middle + side, b, middle - side];
        }
        if (even)
        {
            double side = Math.Max(Math.Abs(d.X), Math.Abs(d.Y));
            b = new Point(a.X + Math.CopySign(side, d.X), a.Y + Math.CopySign(side, d.Y));
        }
        return new[] { a, new Point(b.X, a.Y), b, new Point(a.X, b.Y), a };
    }

    // ── undo and redo ───────────────────────────────────────────────────────────────────────────

    /// A stroke was drawn or erased by hand: one step to take back. The first one opens the tools, for this capture only.
    private void Changed(StrokeCollectionChangedEventArgs e)
    {
        foreach (var stroke in e.Removed)
            if (stroke is MosaicStroke removed)
            {
                covers.Remove(removed);
                ink.Children.Remove(removed.Preview);
            }
        foreach (var stroke in e.Added)
            if (stroke is MosaicStroke added)
            {
                int index = covers.FindIndex(c => c.Order > added.Order);
                if (index < 0) index = covers.Count;
                covers.Insert(index, added);
                ink.Children.Insert(index, added.Preview);
            }
        if (replaying) return;
        undo.Add((e.Added, e.Removed));
        redo.Clear();
        if (!drew)
        {
            drew = true;
            if (!bar.Open) bar.Turn(true);
            Know();
        }
        bar.Tell();
    }

    public void Undo() => Step(undo, redo, true);

    public void Redo() => Step(redo, undo, false);

    private void Step(List<Change> from, List<Change> to, bool back)
    {
        if (from.Count == 0) return;
        var (added, removed) = from[^1];
        from.RemoveAt(from.Count - 1);
        replaying = true;
        try
        {
            ink.Strokes.Remove(back ? added : removed);
            ink.Strokes.Add(back ? removed : added);
        }
        finally
        {
            replaying = false;
        }
        to.Add((added, removed));
        bar.Tell();
    }
}
