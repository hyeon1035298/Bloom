using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Ui.Board;

namespace Bloom.Ui;

/// The lab's canvas: artboards side by side, moved and zoomed as Bloom Board's are (its BoardViewport), with what is
/// chosen framed and the marks of the tool over the pictures. It draws only when something on it changes, and has each
/// picture read about as large as it is shown. What it says is chosen is the screen's to keep: a click only asks
/// (Picked), a frame moved by hand is told (Dragged). The pointer's part is in StudioCanvas.Pointer.cs.
internal sealed partial class StudioCanvas : Panel
{
    /// Room left round the artboards when they are fitted: the names above them, the ask line and its answer below.
    private static readonly Thickness FitRoom = new(26, 44, 26, 118);

    /// All the artboards are shown when that keeps the chosen one at least this large beside its own fit.
    private const double AllShare = 0.62;

    /// How much of the next artboard stays in sight beside one that is fitted alone.
    private const double PeekRoom = 74;

    private const double NameSize = TextSize.Aside, NameRise = 23, NameGap = 9, SelectionLine = 1.5, Handle = 8, TagHeight = 20, GridSteps = 10;

    private readonly BoardViewport view = new();
    private List<StudioBoard> boards = new();
    private StudioSelection? selection;
    private bool grid, touched, resting;

    public StudioCanvas()
    {
        ClipToBounds = true;
        Focusable = true;
        FocusVisualStyle = null;
        UseLayoutRounding = true;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.Linear);
        SizeChanged += (_, _) =>
        {
            if (!touched) Fit();
        };
    }

    public IReadOnlyList<StudioBoard> Boards => boards;

    /// The artboard the rulers count from and whose name is lit.
    public StudioBoard? Chosen { get; private set; }

    public StudioSelection? Selection => selection;

    /// The artboards, the place or the zoom changed (the rulers and the zoom value follow).
    public event Action? ViewChanged;

    /// Lines at every tenth of the chosen artboard.
    public bool Grid
    {
        get => grid;
        set
        {
            grid = value;
            InvalidateVisual();
        }
    }

    /// The artboards are parts of one sheet: fitted, all of them show.
    public bool Sheet { get; init; }

    /// How large one of the chosen artboard's own pixels is on the screen.
    public double Zoom => view.Zoom * (Chosen?.Scale ?? 1);

    /// A place in an artboard's own units on this canvas, on the screen.
    public Rect OnScreen(StudioBoard board, Rect own) => view.WorldToScreen(board.OnCanvas(own));

    /// Shows these artboards; `chosen` is the one the rulers count from. They are fitted again unless they are the ones
    /// shown (by id) and the user has moved or zoomed.
    public void Show(IEnumerable<StudioBoard> next, StudioBoard? chosen)
    {
        var list = next.ToList();
        bool same = list.Count == boards.Count && list.Zip(boards).All(p => p.First.Id == p.Second.Id && Same(p.First.Place, p.Second.Place));
        foreach (var old in boards)
        {
            if (old.Picture is { } was)
            {
                was.Loaded -= InvalidateVisual;
                if (list.TrueForAll(b => !ReferenceEquals(b.Picture, was))) was.Let();
            }
        }
        boards = list;
        foreach (var b in boards)
            if (b.Picture is { } p) p.Loaded += InvalidateVisual;
        var contents = boards.Select(b => b.Content).OfType<UIElement>().ToList();
        foreach (var gone in Children.OfType<UIElement>().Where(c => !contents.Contains(c)).ToList()) Children.Remove(gone);
        foreach (var c in contents)
            if (!Children.Contains(c)) Children.Add(c);
        Chosen = chosen is not null && boards.Contains(chosen) ? chosen : boards.FirstOrDefault();
        selection = null;
        if (!same) touched = false;
        if (touched) Changed();
        else Fit();
    }

    /// The same place but for rounding.
    private static bool Same(Rect a, Rect b)
    {
        const double Off = 0.01;
        return Math.Abs(a.X - b.X) < Off && Math.Abs(a.Y - b.Y) < Off && Math.Abs(a.Width - b.Width) < Off && Math.Abs(a.Height - b.Height) < Off;
    }

    /// Frames a place on an artboard (null: nothing); the artboard becomes the one the rulers count from.
    public void Select(StudioSelection? next)
    {
        selection = next;
        if (next is not null) Chosen = next.Board;
        Changed();
    }

    /// The marks of an artboard changed, or the colours.
    public void Redraw() => Changed();

    /// The artboards brought into view: all of them where that leaves the chosen one large enough, else the chosen one.
    public void Fit()
    {
        touched = false;
        if (Chosen is not { } one || ActualWidth <= 0 || ActualHeight <= 0)
        {
            Changed();
            return;
        }
        var all = boards.Select(b => b.Place).Aggregate(Rect.Union);
        double whole = ZoomFor(all), alone = ZoomFor(one.Place);
        bool every = Sheet || whole >= alone * AllShare;
        var after = boards.Where(b => b.X >= one.Place.Right).Select(b => (double?)b.X).Min();
        // alone, it leaves a little of the one after it in sight
        if (after is { } beside) alone = Math.Min(alone, (ActualWidth - FitRoom.Left - PeekRoom) / (beside - one.X));
        var shown = every ? all : one.Place;
        Bound();
        view.SetZoom(Math.Min(every ? whole : alone, MaxFit / one.Scale));
        double width = shown.Width * view.Zoom, left = FitRoom.Left;
        // alone with others after it, it keeps to the left
        if (every || after is null) left = Math.Max(FitRoom.Left, (ActualWidth - width) / 2);
        view.PanX = Math.Round(left - shown.X * view.Zoom);
        view.PanY = Math.Round(FitRoom.Top - shown.Y * view.Zoom);
        Changed();
    }

    /// The chosen artboard brought into view when some of it is out of sight.
    public void Reveal()
    {
        if (Chosen is { } one && !new Rect(RenderSize).Contains(view.WorldToScreen(one.Place))) Fit();
    }

    /// A small picture is not blown up past this when fitted.
    private const double MaxFit = 2;

    private double ZoomFor(Rect place)
    {
        double w = Math.Max(40, ActualWidth - FitRoom.Left - FitRoom.Right), h = Math.Max(40, ActualHeight - FitRoom.Top - FitRoom.Bottom);
        return Math.Min(w / Math.Max(1, place.Width), h / Math.Max(1, place.Height));
    }

    /// The sizes on the screen an artboard's pixel can be asked for (ZoomTo), the smallest first.
    public static readonly double[] Zooms = [0.25, 0.5, 1, 2];

    /// The zoom at which one of the chosen artboard's pixels is `scale` on the screen, about the middle of the canvas.
    public void ZoomTo(double scale) => ZoomAt(new Point(ActualWidth / 2, ActualHeight / 2), scale / (Chosen?.Scale ?? 1));

    /// The canvas zooms as far as Bloom Board does, and further where its artboards need it: a picture is laid out at a
    /// width of its own whatever its size, so 100% of a very large one is a large zoom and all of a very tall one a small.
    private void Bound()
    {
        if (boards.Count == 0) return;
        double fits = ZoomFor(boards.Select(b => b.Place).Aggregate(Rect.Union));
        view.Least = Math.Min(BoardViewport.MinZoom, Math.Min(fits, Zooms[0] / boards.Max(b => b.Scale)));
        view.Most = Math.Max(BoardViewport.MaxZoom, Zooms[^1] / boards.Min(b => b.Scale));
    }

    private void ZoomAt(Point at, double zoom)
    {
        Bound();
        view.ZoomAt(at, zoom);
        touched = true;
        Changed();
    }

    private void Changed()
    {
        if (Children.Count > 0)
        {
            InvalidateMeasure();
            InvalidateArrange();
        }
        InvalidateVisual();
        ViewChanged?.Invoke();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var b in boards) b.Content?.Measure(Laid(b).Size);
        return new Size(0, 0);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (var b in boards)
            if (b.Content is { } c) c.Arrange(Laid(b));
        return finalSize;
    }

    /// Where a board's control lies on the screen, on whole pixels.
    private Rect Laid(StudioBoard b)
    {
        var r = view.WorldToScreen(b.Place);
        return new Rect(Math.Round(r.X), Math.Round(r.Y), Math.Max(1, Math.Round(r.Width)), Math.Max(1, Math.Round(r.Height)));
    }

    protected override void OnRender(DrawingContext dc)
    {
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var all = new Rect(RenderSize);
        dc.DrawRectangle(StudioInk.Still(StudioStage.Ground), null, all);
        if (resting) return;
        foreach (var b in boards)
        {
            var place = view.WorldToScreen(b.Place);
            if (b.Name.Length > 0) DrawName(dc, b, place, dpi);
            if (!place.IntersectsWith(all) || b.Content is not null) continue;
            if (b.Picture is { } p)
            {
                p.Need(place.Width * dpi);
                if (b.Clear) StudioPen.Checks(dc, place);
                if (p.Source is { } s) dc.DrawImage(s, place);
                else dc.DrawRectangle(StudioInk.Still(Theme.P.Tile), null, place);
            }
            dc.DrawRectangle(null, StudioPen.Line(StudioRule.Ink, 1, false), StudioPen.Snap(place));
            if (grid && b == Chosen) DrawGrid(dc, place);
            b.Marks?.Invoke(new StudioPen(dc, b, view.WorldToScreen, dpi));
        }
        if (selection is { } chosen) DrawSelection(dc, chosen, dpi);
        DrawPointer(dc, dpi);
    }

    private void DrawName(DrawingContext dc, StudioBoard b, Rect place, double dpi)
    {
        bool on = b == Chosen;
        var name = StudioPen.Words(b.Name, NameSize, on ? Theme.P.Text : Theme.P.TextDim, on ? FontWeights.SemiBold : FontWeights.Normal, dpi);
        name.MaxTextWidth = Math.Max(60, place.Width);
        name.MaxLineCount = 1;
        name.Trimming = TextTrimming.CharacterEllipsis;
        dc.DrawText(name, new Point(place.X, place.Y - NameRise));
        if (b.Note.Length == 0 || name.Width + NameGap + 40 > place.Width) return;
        var note = StudioPen.Words(b.Note, NameSize, Theme.P.TextFaint, FontWeights.Normal, dpi);
        note.MaxTextWidth = Math.Max(20, place.Width - name.Width - NameGap);
        note.MaxLineCount = 1;
        note.Trimming = TextTrimming.CharacterEllipsis;
        dc.DrawText(note, new Point(place.X + name.Width + NameGap, place.Y - NameRise));
    }

    private static void DrawGrid(DrawingContext dc, Rect place)
    {
        var pen = StudioPen.Line(StudioInk.GridLine, 1, false);
        for (int i = 1; i < GridSteps; i++)
        {
            double x = Math.Round(place.X + place.Width * i / GridSteps) + 0.5, y = Math.Round(place.Y + place.Height * i / GridSteps) + 0.5;
            dc.DrawLine(pen, new Point(x, place.Top), new Point(x, place.Bottom));
            dc.DrawLine(pen, new Point(place.Left, y), new Point(place.Right, y));
        }
    }

    private void DrawSelection(DrawingContext dc, StudioSelection s, double dpi)
    {
        var r = OnScreen(s.Board, s.Area);
        dc.DrawRectangle(null, new Pen(StudioInk.Mark, SelectionLine), r);
        if (s.Tag is { Length: > 0 } tag)
        {
            var words = StudioPen.Words(tag, 12, StudioInk.OnMark, FontWeights.SemiBold, dpi);
            var plate = new Rect(r.X - SelectionLine / 2, r.Y - TagHeight, words.Width + 14, TagHeight);
            if (plate.Y < 0) plate.Y = r.Y;
            dc.DrawRectangle(StudioInk.Mark, null, plate);
            dc.DrawText(words, new Point(plate.X + 7, plate.Y + (TagHeight - words.Height) / 2));
        }
        if (!s.Movable) return;
        var edge = new Pen(StudioInk.Mark, SelectionLine);
        foreach (var at in HandlePoints(r)) dc.DrawRoundedRectangle(Palette.OffWhiteBrush, edge, new Rect(at.X - Handle / 2, at.Y - Handle / 2, Handle, Handle), 1.5, 1.5);
    }

    /// The frame's handles: its corners and the middles of its sides, in reading order.
    private static Point[] HandlePoints(Rect r)
    {
        double cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
        return [r.TopLeft, new(cx, r.Top), r.TopRight, new(r.Left, cy), new(r.Right, cy), r.BottomLeft, new(cx, r.Bottom), r.BottomRight];
    }

    /// Another page shows: the pictures leave memory, the canvas's last drawing with them, until Wake.
    public void Rest()
    {
        resting = true;
        foreach (var b in boards) b.Picture?.Rest();
        InvalidateVisual();
        UpdateLayout();
    }

    public void Wake()
    {
        if (!resting) return;
        resting = false;
        Changed();
    }

    /// The pictures leave memory: the screen goes.
    public void Let()
    {
        foreach (var b in boards) b.Picture?.Let();
        boards.Clear();
        Children.Clear();
        Chosen = null;
        selection = null;
    }
}
