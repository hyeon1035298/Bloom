using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Board.App;

namespace Bloom.Ui.Board;

/// The board AI's draft cards inside the surface: a visual and logical child between the live card layer and the link
/// layer, moved by the same world transform, holding each draft card where its live card will land (BoardUiPlace). A
/// draft card has a live card's frame (radius, header, width) with an accent dashed edge, 작성 중 where a live card says
/// 라이브, no shadow and no selection; its body is the content it is given, as tall as that content, and below
/// BoardUiLivePolicy.MinZoom only the frame and the header show. Draft cards take no input. A draft card out of the
/// part of the board in sight (Sight) gets an edge mark (BoardDraftEdgeMarker) on a plane in surface pixels, placed again
/// whenever the surface moves the layer; pressing it raises GoTo. BoardUiDraftCards decides what it holds.
internal sealed class BoardDraftLayer : Panel
{
    /// The same corner radius as a live card (BoardCardPainter), and the room a body has before anything is drawn in it.
    private const double Radius = 10, EmptyBody = 30;

    /// The accent edge's width in surface pixels at any zoom.
    private const double EdgeWidth = 1.5;

    /// The glyph BoardCardPainter puts before a live card's title.
    private const char KindGlyph = '';

    /// How far an edge mark keeps from the sight's edges, and from another mark on the same edge (surface pixels).
    private const double MarkInset = 10, MarkGap = 6;

    /// A body height that moves less than this (board units) does not place the marks again.
    private const double HeightEpsilon = 0.5;

    private readonly Dictionary<string, Slot> slots = new(StringComparer.Ordinal);
    private readonly Plane plane = new();
    private double zoom = 1;
    private bool marksQueued;

    public BoardDraftLayer()
    {
        // world units under a scale: rounding to device pixels here would round board units
        UseLayoutRounding = false;
        SnapsToDevicePixels = false;
        ClipToBounds = false;
        SetZIndex(plane, 1); // the marks over every draft card
        Children.Add(plane);
    }

    /// An edge mark was pressed: the view goes to these board bounds (the draft card's).
    public event Action<Rect>? GoTo;

    /// The part of the surface in sight, in surface pixels (left of the chat while it is open); null: the whole surface.
    public Func<Rect>? Sight { get; set; }

    public int Count => slots.Count;

    public IReadOnlyCollection<string> Keys => slots.Keys;

    /// The edge marks shown now.
    internal IEnumerable<BoardDraftEdgeMarker> Marks => plane.Children.OfType<BoardDraftEdgeMarker>();

    /// A draft card `key` with `content` as its body; out of layout until Place puts it somewhere.
    public void Put(string key, FrameworkElement content)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(content);
        Remove(key);
        var slot = new Slot { Child = content, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        slot.SetZoom(zoom);
        slots[key] = slot;
        Children.Add(slot);
    }

    /// Draft card `key` stands with its top-left corner at `at` (board units), `width` wide, headed `title`.
    public void Place(string key, Point at, double width, string title)
    {
        if (!slots.TryGetValue(key, out var slot)) return;
        bool moved = !slot.Placed || slot.At != at || slot.CardWidth != width;
        slot.Placed = true;
        slot.At = at;
        slot.CardWidth = width;
        slot.Visibility = Visibility.Visible;
        if (slot.Title != title)
        {
            slot.Title = title;
            slot.InvalidateVisual();
        }
        if (moved) InvalidateMeasure();
        QueueMarks();
    }

    public bool Remove(string key)
    {
        if (!slots.Remove(key, out var slot)) return false;
        Children.Remove(slot);
        slot.Child = null;
        if (slot.Mark is { } mark) plane.Children.Remove(mark);
        QueueMarks();
        return true;
    }

    /// Where draft card `key` is on the board (null: not placed).
    public Rect? BoundsOf(string key) => slots.TryGetValue(key, out var slot) && slot.Placed ? slot.Bounds : null;

    /// The height of draft card `key`'s body from the last layout (board units, the content alone).
    public double BodyHeight(string key) => slots.TryGetValue(key, out var slot) ? slot.Body : 0;

    /// Draft card `key` keeps the size it has now whatever its content does (its content is being handed over).
    public void Hold(string key)
    {
        if (slots.TryGetValue(key, out var slot)) slot.Held = slot.Body;
    }

    /// The theme or the style changed: every frame and mark drawn again in it.
    public void Restyle()
    {
        foreach (var slot in slots.Values) slot.InvalidateVisual();
        foreach (var mark in Marks) mark.InvalidateVisual();
    }

    /// The sight changed (the chat opened or closed, the window was resized): the marks placed again.
    public void RefreshMarks() => QueueMarks();

    internal void Clear()
    {
        foreach (var slot in slots.Values) slot.Child = null;
        slots.Clear();
        Children.Clear();
        plane.Children.Clear();
        Children.Add(plane);
        GoTo = null;
        Sight = null;
    }

    /// Each placed draft card is measured at its width with no height limit: its content says how tall it is.
    protected override Size MeasureOverride(Size availableSize)
    {
        bool grew = false;
        foreach (var slot in slots.Values)
        {
            if (!slot.Placed) continue;
            double before = slot.DesiredSize.Height;
            slot.Measure(new Size(slot.CardWidth, double.PositiveInfinity));
            grew |= Math.Abs(slot.DesiredSize.Height - before) > HeightEpsilon;
        }
        plane.Measure(availableSize);
        if (grew) QueueMarks();
        return default;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (var slot in slots.Values)
            if (slot.Placed) slot.Arrange(new Rect(slot.At, new Size(slot.CardWidth, slot.DesiredSize.Height)));
        plane.Arrange(new Rect(finalSize));
        return finalSize;
    }

    /// The surface moved the layer (a pan or a zoom): the marks' plane keeps to surface pixels, the frames' edges to one
    /// width on the screen, and the marks follow the cards.
    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property != RenderTransformProperty) return;
        var world = RenderTransform?.Value ?? Matrix.Identity;
        var back = world;
        if (back.HasInverse) back.Invert();
        var toSurface = new MatrixTransform(back);
        toSurface.Freeze();
        plane.RenderTransform = toSurface;
        double next = world.M11 > 0 ? world.M11 : 1;
        if (next != zoom)
        {
            zoom = next;
            foreach (var slot in slots.Values) slot.SetZoom(zoom);
        }
        SyncMarks();
    }

    /// Marks are placed after layout (a card's height comes from its measure) and never inside a layout pass.
    private void QueueMarks()
    {
        if (marksQueued) return;
        marksQueued = true;
        _ = Dispatcher.BeginInvoke(() =>
        {
            marksQueued = false;
            SyncMarks();
        }, DispatcherPriority.Loaded);
    }

    /// One mark for each placed draft card that does not meet the sight, on the edge toward it; marks on the same edge are
    /// kept apart along it.
    private void SyncMarks()
    {
        var world = RenderTransform?.Value ?? Matrix.Identity;
        Rect sight = Sight?.Invoke() ?? new Rect(RenderSize);
        var shown = new List<(BoardDraftEdgeMarker Mark, Rect At, Vector Toward)>();
        foreach (var slot in slots.Values)
        {
            Rect card = slot.Bounds;
            card.Transform(world);
            if (!slot.Placed || sight.IsEmpty || sight.IntersectsWith(card))
            {
                if (slot.Mark is { } gone)
                {
                    plane.Children.Remove(gone);
                    slot.Mark = null;
                }
                continue;
            }
            var mark = slot.Mark;
            if (mark is null)
            {
                var owner = slot;
                mark = new BoardDraftEdgeMarker(() => GoTo?.Invoke(owner.Bounds));
                slot.Mark = mark;
                plane.Children.Add(mark);
            }
            mark.Title = slot.Title;
            mark.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var (at, toward) = BoardDraftEdgeMarker.Spot(sight, card, mark.DesiredSize, MarkInset, BoardToolPill.BottomReserve);
            shown.Add((mark, at, toward));
        }
        foreach (var edge in shown.GroupBy(s => s.Toward))
        {
            bool across = edge.Key.X != 0; // marks on the left or right edge are kept apart down it, the others across it
            double next = double.NegativeInfinity;
            foreach (var (mark, at, toward) in edge.OrderBy(s => across ? s.At.Y : s.At.X))
            {
                var place = at;
                if (across) place.Y = Math.Max(place.Y, next);
                else place.X = Math.Max(place.X, next);
                next = (across ? place.Bottom : place.Right) + MarkGap;
                mark.At = place;
                mark.Toward = toward;
            }
        }
        plane.InvalidateArrange();
    }

    /// One draft card: its frame drawn here, its content below the header.
    private sealed class Slot : Decorator
    {
        /// One surface pixel in board units.
        private double px = 1;

        public bool Placed { get; set; }

        public Point At { get; set; }

        public double CardWidth { get; set; }

        public string Title { get; set; } = "";

        /// The body's height kept while the content is being handed over (NaN: the content's own).
        public double Held { get; set; } = double.NaN;

        public BoardDraftEdgeMarker? Mark { get; set; }

        /// The body's height from the last measure (board units).
        public double Body { get; private set; }

        public Rect Bounds => new(At, new Size(CardWidth, Math.Max(BoardPlacement.CardHeader, DesiredSize.Height)));

        /// The zoom the layer is drawn at: the edge stays one width on the screen; below MinZoom the body hides.
        public void SetZoom(double zoom)
        {
            px = 1 / zoom;
            bool lean = zoom < BoardUiLivePolicy.MinZoom;
            if (Child is { } content) content.Visibility = lean ? Visibility.Hidden : Visibility.Visible;
            InvalidateVisual();
        }

        protected override Size MeasureOverride(Size constraint)
        {
            double content = 0;
            if (Child is { } child)
            {
                child.Measure(new Size(CardWidth, double.PositiveInfinity));
                content = child.DesiredSize.Height;
            }
            Body = double.IsNaN(Held) ? Math.Max(EmptyBody, content) : Held;
            return new Size(CardWidth, BoardPlacement.CardHeader + Body);
        }

        protected override Size ArrangeOverride(Size arrangeSize)
        {
            Child?.Arrange(new Rect(0, BoardPlacement.CardHeader, arrangeSize.Width, Math.Max(Body, Child.DesiredSize.Height)));
            var shape = new RectangleGeometry(new Rect(arrangeSize), Radius, Radius);
            shape.Freeze();
            Clip = shape;
            return arrangeSize;
        }

        protected override void OnRender(DrawingContext dc)
        {
            var c = BoardCanvasColors.FromTheme();
            var card = new Rect(RenderSize);
            double header = BoardPlacement.CardHeader, mid = header / 2;
            dc.DrawRoundedRectangle(BoardPaintKit.Fill(c.CardBg), null, card, Radius, Radius);
            dc.DrawRectangle(BoardPaintKit.Fill(c.CardHeaderBg), null, new Rect(0, 0, card.Width, header));
            dc.DrawLine(BoardPaintKit.Line(c.CardBorder, px, dashed: true), new Point(0, header - (px / 2)), new Point(card.Width, header - (px / 2)));
            // the live card's header: its kind glyph, its title, and 작성 중 where a live card says 라이브
            BoardPaintKit.Glyph(dc, KindGlyph, 12, c.TextDim, new Point(15, mid));
            double left = 27, right = card.Width - 8;
            string state = Tr("작성 중", "Writing");
            if (right - left > 96)
            {
                double width = BoardPaintKit.PillWidth(state, 80, true);
                BoardPaintKit.Pill(dc, right - width, mid - (BoardPaintKit.PillHeight / 2), state, c.AccentSoft, c.AccentChipText, 80, dot: c.Accent);
                right -= width + 6;
            }
            if (right - left > 12 && Title.Length > 0)
                BoardPaintKit.DrawMid(dc, BoardPaintKit.Text(Title, BoardPaintKit.Semi, 11.5, c.Text, right - left), left, mid);
            double edge = EdgeWidth * px;
            dc.DrawRoundedRectangle(null, BoardPaintKit.Line(c.Accent, edge, dashed: true), Rect.Inflate(card, -edge / 2, -edge / 2), Radius, Radius);
        }
    }

    /// The marks in surface pixels: the layer's world transform undone, each mark at its At.
    private sealed class Plane : Panel
    {
        protected override Size MeasureOverride(Size availableSize)
        {
            foreach (UIElement child in InternalChildren) child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return default;
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            foreach (var mark in InternalChildren.OfType<BoardDraftEdgeMarker>()) mark.Arrange(mark.At);
            return finalSize;
        }
    }
}
