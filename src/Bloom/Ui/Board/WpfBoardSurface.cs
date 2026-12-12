using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Board.Core;
using Bloom.Core;

namespace Bloom.Ui.Board;

/// The board view: pure WPF, six DrawingVisual layers (ground and dot grid, frames, cards, links, markup, overlay). The
/// four board layers are drawn in board (world) coordinates, only what falls in the visible part plus a margin, and moved
/// by one transform while panning; they are drawn again when the view leaves that part, the zoom drifts or the board
/// changes. The overlay (selection chrome, ghosts while dragging, the stroke being drawn, peers' cursors, the laser, the
/// drop hint) is drawn in screen coordinates on every change. Painters draw in board coordinates. Between the cards and
/// the links sits the live card layer (BoardUiLayer, WpfBoardSurface.UiLayer.cs): real controls in hosted cards' bodies.
internal sealed partial class WpfBoardSurface : FrameworkElement, IBoardSurface, IStyled, IDisposable
{
    /// How much past the visible part the board layers are drawn (each side, as a share of the visible size).
    private const double CullMargin = 0.5;

    /// The zoom may drift this far from the one the board layers were drawn at before they are drawn again.
    private const double ZoomDriftLow = 0.8, ZoomDriftHigh = 1.25;

    /// The world distance between grid dots at 100%.
    private const double GridStep = 24;

    /// A peer's cursor not moved for this long is no longer shown.
    private const long CursorStaleMs = 15_000;

    private const double FocusMs = 280;

    private readonly BoardUiState state;
    private readonly IBoardCardPainter cardPainter;
    private readonly IBoardMarkupPainter markupPainter;
    private readonly BoardLodCache lodCache;
    private readonly VisualCollection visuals;
    private readonly DrawingVisual groundLayer = new();
    private readonly DrawingVisual frameLayer = new();
    private readonly DrawingVisual cardLayer = new();
    private readonly DrawingVisual linkLayer = new();
    private readonly DrawingVisual markupLayer = new();
    private readonly DrawingVisual overlayLayer = new();
    private readonly DispatcherTimer settleTimer;
    private readonly HashSet<string> paintFailures = new(StringComparer.Ordinal);
    private readonly Action redraw;

    private BoardCanvasColors colors;
    private Ink ink;
    private List<BoardItem> liveItems = [];
    private Dictionary<string, BoardItem> liveById = new(StringComparer.Ordinal);
    private Rect renderedWorld = Rect.Empty;
    private double renderedZoom;
    private double appliedZoom = double.NaN, appliedPanX, appliedPanY;
    private bool groundDirty = true, sceneDirty = true, overlayDirty = true, renderQueued;
    private bool fitPending;
    private Rect? focusPending;
    private string? hoveredItemId;
    private string? dropTargetCardId;
    private bool disposed;

    private Stopwatch? focusClock;
    private Point focusFromCenter, focusToCenter;
    private double focusFromZoom, focusToZoom;

    public WpfBoardSurface(BoardUiState state, IBoardCardPainter cardPainter, IBoardMarkupPainter markupPainter, BoardLodCache lodCache)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(cardPainter);
        ArgumentNullException.ThrowIfNull(markupPainter);
        ArgumentNullException.ThrowIfNull(lodCache);
        this.state = state;
        this.cardPainter = cardPainter;
        this.markupPainter = markupPainter;
        this.lodCache = lodCache;
        visuals = new VisualCollection(this) { groundLayer, frameLayer, cardLayer, uiLayer, draftLayer, linkLayer, markupLayer, overlayLayer };
        InitUiLayer();
        InitDraftLayer();
        colors = BoardCanvasColors.FromTheme();
        ink = new Ink(colors);
        redraw = Invalidate;
        settleTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(140) };
        settleTimer.Tick += OnSettle;

        Focusable = true;
        FocusVisualStyle = null;
        ClipToBounds = true;
        AllowDrop = true;
        SnapsToDevicePixels = true;

        RebuildIndex();
        state.SnapshotChanged += OnSnapshotChanged;
        state.SelectionChanged += OnSelectionChanged;
        state.ViewportChanged += OnViewportChanged;
        state.ToolChanged += OnToolChanged;
        state.UiModeChanged += OnUiModeChanged;
        state.RemoteLaserDot += OnRemoteLaserDot;
        SizeChanged += OnSizeChanged;
        UpdateCursor();
    }

    public BoardViewport Viewport => state.Viewport;

    /// The LOD cache goes with the surface (Dispose) when set; otherwise whoever made it keeps it.
    public bool OwnsLodCache { get; init; }

    public Rect VisibleWorldBounds =>
        RenderSize.Width > 0 && RenderSize.Height > 0 ? Viewport.ScreenToWorld(new Rect(RenderSize)) : Rect.Empty;

    protected override int VisualChildrenCount => visuals.Count;

    public Point ScreenToWorld(Point screen) => Viewport.ScreenToWorld(screen);

    public Point WorldToScreen(Point world) => Viewport.WorldToScreen(world);

    public void Invalidate()
    {
        if (disposed) return;
        sceneDirty = true;
        overlayDirty = true;
        QueueRender();
    }

    public void FitToContent()
    {
        StopFocusAnimation();
        if (RenderSize.Width <= 1 || RenderSize.Height <= 1)
        {
            fitPending = true;
            return;
        }
        fitPending = false;
        Viewport.FitRect(BoardUiState.ComputeContentBounds(state.Doc), RenderSize);
        state.NotifyViewportChanged();
    }

    /// The zoom set to `zoom` around the middle of the view (1: 100%).
    public void ZoomTo(double zoom)
    {
        StopFocusAnimation();
        Viewport.ZoomAt(new Point(RenderSize.Width * 0.5, RenderSize.Height * 0.5), zoom);
        state.NotifyViewportChanged();
    }

    public void FocusItem(string itemId)
    {
        if (disposed || string.IsNullOrEmpty(itemId)) return;
        Rect target;
        if (state.FindLiveItem(itemId) is { } item)
        {
            target = ItemBounds(item);
            state.SetSelection([item.Id], item.Id);
        }
        else if (state.Doc.Frames.Find(f => f.Id == itemId) is { } frame)
        {
            target = FrameRect(frame);
            state.SelectFrame(frame.Id);
        }
        else if (state.Doc.Comments.Find(c => c.Id == itemId) is { } comment)
        {
            target = new Rect(comment.X - 160, comment.Y - 120, 320, 240);
            state.SelectComment(comment.Id);
        }
        else return;
        AnimateTo(target);
    }

    public void Restyle()
    {
        if (disposed) return;
        colors = BoardCanvasColors.FromTheme();
        ink = new Ink(colors);
        groundDirty = true;
        Invalidate();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        state.SnapshotChanged -= OnSnapshotChanged;
        state.SelectionChanged -= OnSelectionChanged;
        state.ViewportChanged -= OnViewportChanged;
        state.ToolChanged -= OnToolChanged;
        state.UiModeChanged -= OnUiModeChanged;
        state.RemoteLaserDot -= OnRemoteLaserDot;
        SizeChanged -= OnSizeChanged;
        settleTimer.Stop();
        settleTimer.Tick -= OnSettle;
        StopFocusAnimation();
        DisposeInput();
        CloseContextMenu();
        DisposeUiLayer();
        DisposeDraftLayer();
        visuals.Clear();
        liveItems = [];
        liveById = new(StringComparer.Ordinal);
        if (OwnsLodCache) lodCache.Dispose();
    }

    protected override Visual GetVisualChild(int index) => visuals[index];

    /// The whole surface takes the mouse, drawn or not (the board continues past what is drawn).
    protected override HitTestResult HitTestCore(PointHitTestParameters hitTestParameters)
    {
        ArgumentNullException.ThrowIfNull(hitTestParameters);
        return new Rect(RenderSize).Contains(hitTestParameters.HitPoint)
            ? new PointHitTestResult(this, hitTestParameters.HitPoint)
            : base.HitTestCore(hitTestParameters);
    }

    private void OnSnapshotChanged()
    {
        RebuildIndex();
        if (hoveredItemId is not null && !liveById.ContainsKey(hoveredItemId)) hoveredItemId = null;
        if (dropTargetCardId is not null && !liveById.ContainsKey(dropTargetCardId)) dropTargetCardId = null;
        ForgetMissingMarkup();
        Invalidate();
    }

    private void OnSelectionChanged()
    {
        OnStateSelectionChanged();
        Invalidate();
    }

    private void OnViewportChanged()
    {
        if (disposed) return;
        overlayDirty = true;
        QueueRender();
    }

    private void OnToolChanged()
    {
        CancelToolDrag();
        UpdateCursor();
        Invalidate();
    }

    private void OnUiModeChanged() => Invalidate();

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        groundDirty = true;
        if (fitPending) FitToContent();
        else if (focusPending is { } pending)
        {
            focusPending = null;
            AnimateTo(pending);
        }
        Invalidate();
    }

    private void OnSettle(object? sender, EventArgs e)
    {
        settleTimer.Stop();
        if (disposed || renderedZoom == Viewport.Zoom) return;
        sceneDirty = true;
        QueueRender();
    }

    private void RebuildIndex()
    {
        var doc = state.Doc;
        var live = new List<BoardItem>(doc.Items.Count);
        var byId = new Dictionary<string, BoardItem>(StringComparer.Ordinal);
        foreach (var item in doc.Items)
        {
            if (item.DeletedAt is not null) continue;
            live.Add(item);
            byId[item.Id] = item;
        }
        live.Sort(CompareByZ);
        liveItems = live;
        liveById = byId;
    }

    private static int CompareByZ(BoardItem a, BoardItem b)
    {
        int c = a.Z.CompareTo(b.Z);
        if (c != 0) return c;
        c = a.CreatedAt.CompareTo(b.CreatedAt);
        return c != 0 ? c : string.CompareOrdinal(a.Id, b.Id);
    }

    private void QueueRender()
    {
        if (renderQueued || disposed) return;
        renderQueued = true;
        _ = Dispatcher.InvokeAsync(RenderPending, DispatcherPriority.Render);
    }

    private void RequestOverlay()
    {
        overlayDirty = true;
        QueueRender();
    }

    private void RenderPending()
    {
        renderQueued = false;
        if (disposed) return;
        SyncViewport();
        SyncUiInput();
        SyncUiLayer(sceneDirty);
        if (groundDirty) RenderGround();
        if (sceneDirty) RenderScene();
        if (overlayDirty) RenderOverlay();
    }

    /// The board layers follow the pan and zoom through their transform; they are drawn again only when the view leaves
    /// what they hold or the zoom drifts too far (and once the zoom settles, so pictures and lines are drawn for it).
    private void SyncViewport()
    {
        var vp = Viewport;
        if (vp.Zoom == appliedZoom && vp.PanX == appliedPanX && vp.PanY == appliedPanY) return;
        appliedZoom = vp.Zoom;
        appliedPanX = vp.PanX;
        appliedPanY = vp.PanY;
        var world = WorldTransform();
        frameLayer.Transform = world;
        cardLayer.Transform = world;
        uiLayer.RenderTransform = world;
        draftLayer.RenderTransform = world;
        linkLayer.Transform = world;
        markupLayer.Transform = world;
        groundDirty = true;
        overlayDirty = true;
        double drift = renderedZoom > 0 ? vp.Zoom / renderedZoom : 0;
        Rect visible = VisibleWorldBounds;
        if (renderedWorld.IsEmpty || visible.IsEmpty || !renderedWorld.Contains(visible) || drift < ZoomDriftLow || drift > ZoomDriftHigh)
            sceneDirty = true;
        else if (drift != 1)
        {
            settleTimer.Stop();
            settleTimer.Start();
        }
    }

    private MatrixTransform WorldTransform()
    {
        var vp = Viewport;
        var transform = new MatrixTransform(vp.Zoom, 0, 0, vp.Zoom, vp.PanX, vp.PanY);
        transform.Freeze();
        return transform;
    }

    private void RenderGround()
    {
        groundDirty = false;
        using var dc = groundLayer.RenderOpen();
        var view = new Rect(RenderSize);
        if (view.Width <= 0 || view.Height <= 0) return;
        dc.DrawRectangle(ink.Ground, null, view);
        dc.DrawRectangle(DotGridBrush(), null, view);
    }

    /// One tiled brush for the dots: their spacing doubles or halves as the zoom goes, so they stay 14–56 px apart.
    private DrawingBrush DotGridBrush()
    {
        var vp = Viewport;
        double s = GridStep * vp.Zoom;
        while (s < 14) s *= 2;
        while (s > 56) s /= 2;
        double r = Math.Clamp(s * 0.05, 0.9, 1.5);
        var cell = new DrawingGroup();
        cell.Children.Add(new GeometryDrawing(ink.Clear, null, new RectangleGeometry(new Rect(0, 0, s, s))));
        cell.Children.Add(new GeometryDrawing(ink.Dot, null, new EllipseGeometry(new Point(s * 0.5, s * 0.5), r, r)));
        double ox = Mod(vp.PanX - (s * 0.5), s);
        double oy = Mod(vp.PanY - (s * 0.5), s);
        var brush = new DrawingBrush(cell)
        {
            TileMode = TileMode.Tile,
            Stretch = Stretch.None,
            Viewbox = new Rect(0, 0, s, s),
            ViewboxUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(ox, oy, s, s),
            ViewportUnits = BrushMappingMode.Absolute,
        };
        brush.Freeze();
        return brush;
    }

    private static double Mod(double value, double m) => ((value % m) + m) % m;

    /// Frames, cards (by Z), links and markup that fall in the visible part plus a margin, each layer in board coordinates.
    private void RenderScene()
    {
        sceneDirty = false;
        var doc = state.Doc;
        Rect visible = VisibleWorldBounds;
        if (visible.IsEmpty)
        {
            renderedWorld = Rect.Empty;
            ClearSceneLayers();
            return;
        }
        Rect cull = visible;
        cull.Inflate(visible.Width * CullMargin, visible.Height * CullMargin);
        renderedWorld = cull;
        renderedZoom = Viewport.Zoom;
        double zoom = renderedZoom;

        using (var dc = frameLayer.RenderOpen())
        {
            foreach (var frame in doc.Frames)
            {
                if (frame.Id == movingFrameId || !cull.IntersectsWith(FrameCullBounds(frame))) continue;
                try
                {
                    markupPainter.DrawFrame(dc, frame, doc, frame.Id == state.SelectedFrameId, colors);
                }
                catch (Exception e)
                {
                    PaintFailed(frame.Id, e);
                }
            }
        }

        using (var dc = cardLayer.RenderOpen())
        {
            foreach (var item in liveItems)
            {
                if (IsInDrag(item.Id) || !cull.IntersectsWith(ItemCullBounds(item))) continue;
                DrawCardSafe(dc, item, doc, state.BoardDir, lodCache, zoom, state.SelectedItemIds.Contains(item.Id), item.Id == hoveredItemId, item.Id == dropTargetCardId);
            }
        }

        using (var dc = linkLayer.RenderOpen())
        {
            foreach (var link in doc.Links)
            {
                if (!liveById.TryGetValue(link.FromId, out var from) || !liveById.TryGetValue(link.ToId, out var to)) continue;
                if (IsInDrag(from.Id) || IsInDrag(to.Id)) continue;
                Rect span = ItemBounds(from);
                span.Union(ItemBounds(to));
                if (!cull.IntersectsWith(span)) continue;
                try
                {
                    markupPainter.DrawLink(dc, link, doc, colors);
                }
                catch (Exception e)
                {
                    PaintFailed(link.Id, e);
                }
            }
        }

        using (var dc = markupLayer.RenderOpen())
        {
            if (state.ShowMarkup) DrawMarkup(dc, doc, state.BoardDir, cull, lodCache, live: true);
        }
    }

    private void ClearSceneLayers()
    {
        using (frameLayer.RenderOpen()) { }
        using (cardLayer.RenderOpen()) { }
        using (linkLayer.RenderOpen()) { }
        using (markupLayer.RenderOpen()) { }
    }

    /// Strokes, stamps and pin comments inside `cull`. Live (the view, not an export): what moves with the dragged cards
    /// (and what the eraser has taken) is left to the overlay, and the selected comment is drawn selected.
    private void DrawMarkup(DrawingContext dc, BoardDoc doc, string boardDir, Rect cull, IBoardImageProvider images, bool live)
    {
        foreach (var stroke in doc.Strokes)
        {
            if (live && (erasedStrokes.Contains(stroke.Id) || IsInDrag(stroke.AttachedToItemId))) continue;
            if (stroke.AttachedToItemId is null && !cull.IntersectsWith(StrokeBounds(stroke))) continue;
            try
            {
                markupPainter.DrawStroke(dc, stroke, doc, colors);
            }
            catch (Exception e)
            {
                PaintFailed(stroke.Id, e);
            }
        }
        foreach (var stamp in doc.Stamps)
        {
            if (live && (erasedStamps.Contains(stamp.Id) || IsInDrag(stamp.AttachedToItemId))) continue;
            if (!cull.IntersectsWith(StampBounds(stamp))) continue;
            try
            {
                markupPainter.DrawStamp(dc, stamp, doc, boardDir, images, colors, redraw);
            }
            catch (Exception e)
            {
                PaintFailed(stamp.Id, e);
            }
        }
        foreach (var comment in doc.Comments)
        {
            if (live && (IsInDrag(comment.TargetItemId) || comment.Id == liftedCommentId)) continue;
            if (!cull.IntersectsWith(CommentBounds(comment))) continue;
            try
            {
                markupPainter.DrawPinComment(dc, comment, doc, live && comment.Id == state.SelectedCommentId, colors);
            }
            catch (Exception e)
            {
                PaintFailed(comment.Id, e);
            }
        }
    }

    private void DrawCardSafe(DrawingContext dc, BoardItem item, BoardDoc doc, string boardDir, IBoardImageProvider images, double zoom, bool selected, bool hovered, bool dropHighlighted)
    {
        try
        {
            cardPainter.DrawCard(dc, item, doc, boardDir, images, zoom, selected, hovered, dropHighlighted, colors, redraw);
            if (uiLayer.Count > 0) DrawUiPicture(dc, item, zoom * VisualTreeHelper.GetDpi(this).PixelsPerDip, 1 / zoom, always: false);
        }
        catch (Exception e)
        {
            PaintFailed(item.Id, e);
        }
    }

    /// A painter that throws on one thing is logged once for it; the rest of the board is still drawn.
    private void PaintFailed(string id, Exception e)
    {
        if (paintFailures.Add(id)) Log.Error("board paint " + id, e);
    }

    /// Screen space: ghosts of what is dragged, the stroke or frame being drawn, the selection's handles, the marquee,
    /// the laser, peers' cursors and the drop hint.
    private void RenderOverlay()
    {
        overlayDirty = false;
        using var dc = overlayLayer.RenderOpen();
        if (RenderSize.Width <= 0 || RenderSize.Height <= 0) return;
        var doc = state.Doc;
        var vp = Viewport;

        dc.PushTransform(WorldTransform());
        DrawDragGhosts(dc, doc);
        DrawCommentGhost(dc, doc);
        if (previewStroke is { } stroke)
        {
            try
            {
                markupPainter.DrawStroke(dc, stroke, doc, colors);
            }
            catch (Exception e)
            {
                PaintFailed(stroke.Id, e);
            }
        }
        if (previewStamp is { } stamp)
        {
            try
            {
                markupPainter.DrawStamp(dc, stamp, doc, state.BoardDir, lodCache, colors, redraw);
            }
            catch (Exception e)
            {
                PaintFailed(stamp.Id, e);
            }
        }
        dc.Pop();

        if (drag == DragMode.Frame && dragStarted)
        {
            Rect r = vp.WorldToScreen(new Rect(downWorld, ScreenToWorld(lastScreen)));
            dc.DrawRectangle(ink.FramePreviewFill, ink.DashPen, r);
        }
        DrawSelectionChrome(dc);
        if (drag == DragMode.Marquee && dragStarted)
            dc.DrawRectangle(ink.SelectionFill, ink.SelectionPen, new Rect(downScreen, lastScreen));
        DrawLaser(dc);
        DrawRemoteCursors(dc);
        DrawConnecting(dc);
        DrawDropHint(dc);
    }

    /// Moving cards (and the frame and markup that go with them) at the drag's offset; a card being resized or split at
    /// its new shape.
    private void DrawDragGhosts(DrawingContext dc, BoardDoc doc)
    {
        if (ghost is { } shaped)
            DrawCardSafe(dc, shaped, doc, state.BoardDir, lodCache, Viewport.Zoom, true, false, false);
        if (drag != DragMode.Move || (movingIds.Count == 0 && movingFrameId is null)) return;
        dc.PushTransform(new TranslateTransform(moveDelta.X, moveDelta.Y));
        try
        {
            if (movingFrameId is not null && doc.Frames.Find(f => f.Id == movingFrameId) is { } frame)
                markupPainter.DrawFrame(dc, frame, doc, true, colors);
            foreach (var item in liveItems)
                if (movingIds.Contains(item.Id))
                    DrawCardSafe(dc, item, doc, state.BoardDir, lodCache, Viewport.Zoom, state.SelectedItemIds.Contains(item.Id), false, false);
            if (state.ShowMarkup)
            {
                foreach (var stroke in doc.Strokes)
                    if (IsInDrag(stroke.AttachedToItemId)) markupPainter.DrawStroke(dc, stroke, doc, colors);
                foreach (var stamp in doc.Stamps)
                    if (IsInDrag(stamp.AttachedToItemId)) markupPainter.DrawStamp(dc, stamp, doc, state.BoardDir, lodCache, colors, redraw);
                foreach (var comment in doc.Comments)
                    if (IsInDrag(comment.TargetItemId)) markupPainter.DrawPinComment(dc, comment, doc, comment.Id == state.SelectedCommentId, colors);
            }
        }
        catch (Exception e)
        {
            PaintFailed("drag", e);
        }
        finally
        {
            dc.Pop();
        }
    }

    /// The single selected card's eight resize handles, and the outline of a selected stroke or stamp.
    private void DrawSelectionChrome(DrawingContext dc)
    {
        if (drag is DragMode.None or DragMode.Resize && ResizeTarget() is { } item)
        {
            Rect screen = Viewport.WorldToScreen(ghost is { } g && g.Id == item.Id ? ItemBounds(g) : ItemBounds(item));
            foreach (var handle in HandleRects(screen))
                dc.DrawRoundedRectangle(ink.HandleFill, ink.HandlePen, handle, 2, 2);
        }
        if (selectedMarkup is { } mark && MarkupBounds(mark) is { } bounds)
        {
            Rect screen = Viewport.WorldToScreen(bounds);
            screen.Inflate(4, 4);
            dc.DrawRectangle(null, ink.DashPen, screen);
        }
    }

    /// Every laser on the board, this one's and the guests': each owner's press a trail of its own that fades as it ages,
    /// and a glowing head where each owner's pointer is while its last dot is still fresh.
    private void DrawLaser(DrawingContext dc)
    {
        if (laserDots.Count == 0) return;
        long now = NowMs();
        var previous = new Dictionary<(string Owner, int Stroke), Point>();
        var heads = new Dictionary<string, BoardLaserDot>(StringComparer.Ordinal);
        foreach (var dot in laserDots)
        {
            double age = Math.Clamp((now - dot.CreatedMs) / LaserFadeMs, 0, 1);
            byte alpha = (byte)(255 * (1 - age));
            Point p = WorldToScreen(new Point(dot.WorldX, dot.WorldY));
            if (previous.TryGetValue((dot.Owner, dot.Stroke), out Point q) && alpha > 0)
            {
                var pen = new Pen(new SolidColorBrush(WithAlpha(colors.Danger, alpha)), 4 * (1 - (age * 0.6)))
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round,
                };
                dc.DrawLine(pen, q, p);
            }
            previous[(dot.Owner, dot.Stroke)] = p;
            heads[dot.Owner] = dot;
        }
        foreach (var head in heads.Values)
        {
            if (now - head.CreatedMs >= LaserFadeMs) continue;
            Point p = WorldToScreen(new Point(head.WorldX, head.WorldY));
            dc.DrawEllipse(ink.LaserGlow, null, p, 11, 11);
            dc.DrawEllipse(ink.LaserCore, null, p, 4.5, 4.5);
        }
    }

    private void DrawRemoteCursors(DrawingContext dc)
    {
        if (state.RemoteCursors.Count == 0) return;
        long now = NowMs();
        double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        foreach (var cursor in state.RemoteCursors.Values)
        {
            if (now - cursor.UpdatedMs > CursorStaleMs) continue;
            Point p = WorldToScreen(new Point(cursor.WorldX, cursor.WorldY));
            if (p.X < -40 || p.Y < -40 || p.X > RenderSize.Width + 40 || p.Y > RenderSize.Height + 40) continue;
            Color color = ParseColor(cursor.ColorHex, colors.PeerBadgeBg);
            var fill = new SolidColorBrush(color);
            fill.Freeze();
            var arrow = new StreamGeometry();
            using (var g = arrow.Open())
            {
                g.BeginFigure(p, true, true);
                g.LineTo(new Point(p.X, p.Y + 17), true, false);
                g.LineTo(new Point(p.X + 4.6, p.Y + 12.8), true, false);
                g.LineTo(new Point(p.X + 11.5, p.Y + 12.4), true, false);
            }
            arrow.Freeze();
            dc.DrawGeometry(fill, ink.CursorOutline, arrow);
            if (string.IsNullOrWhiteSpace(cursor.Nick)) continue;
            var text = Label(cursor.Nick, 11.5, ink.PeerText, dip);
            var pill = new Rect(p.X + 12, p.Y + 16, text.Width + 14, text.Height + 6);
            dc.DrawRoundedRectangle(fill, null, pill, pill.Height / 2, pill.Height / 2);
            dc.DrawText(text, new Point(pill.X + 7, pill.Y + 3));
        }
    }

    /// The pill beside the pointer while a chat bubble or a file is dragged over the board.
    private void DrawDropHint(DrawingContext dc)
    {
        if (dropHint is not null) DrawHintPill(dc, dropHint, dropHintScreen);
    }

    /// An accent pill with `hint` just below and right of the pointer at `at` (screen), kept inside the board.
    private void DrawHintPill(DrawingContext dc, string hint, Point at)
    {
        double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var text = Label(hint, 12.5, ink.PillText, dip, FontWeights.SemiBold);
        double w = text.Width + 22, h = text.Height + 10;
        double x = Math.Min(at.X + 16, RenderSize.Width - w - 8);
        double y = Math.Min(at.Y + 20, RenderSize.Height - h - 8);
        var pill = new Rect(Math.Max(8, x), Math.Max(8, y), w, h);
        dc.DrawRoundedRectangle(ink.PillFill, ink.PillEdge, pill, h / 2, h / 2);
        dc.DrawText(text, new Point(pill.X + 11, pill.Y + 5));
    }

    private static FormattedText Label(string text, double size, Brush brush, double pixelsPerDip, FontWeight? weight = null) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(Theme.Sans, FontStyles.Normal, weight ?? FontWeights.Medium, FontStretches.Normal), size, brush, pixelsPerDip);

    private void AnimateTo(Rect world)
    {
        if (RenderSize.Width <= 1 || RenderSize.Height <= 1)
        {
            focusPending = world;
            return;
        }
        const double pad = 96;
        double fit = Math.Min((RenderSize.Width - (pad * 2)) / Math.Max(1, world.Width), (RenderSize.Height - (pad * 2)) / Math.Max(1, world.Height));
        focusFromZoom = Viewport.Zoom;
        focusToZoom = Math.Clamp(fit, 0.25, 1.5);
        focusFromCenter = ScreenToWorld(new Point(RenderSize.Width * 0.5, RenderSize.Height * 0.5));
        focusToCenter = new Point(world.X + (world.Width * 0.5), world.Y + (world.Height * 0.5));
        bool running = focusClock is not null;
        focusClock = Stopwatch.StartNew();
        if (!running) CompositionTarget.Rendering += OnFocusFrame;
    }

    /// One step of the move to a focused card: the centre slides and the zoom eases (in log space), ease-out cubic.
    private void OnFocusFrame(object? sender, EventArgs e)
    {
        if (focusClock is null || disposed)
        {
            StopFocusAnimation();
            return;
        }
        double t = Math.Min(1, focusClock.Elapsed.TotalMilliseconds / FocusMs);
        double k = 1 - Math.Pow(1 - t, 3);
        double zoom = Math.Exp(Math.Log(focusFromZoom) + ((Math.Log(focusToZoom) - Math.Log(focusFromZoom)) * k));
        var center = new Point(
            focusFromCenter.X + ((focusToCenter.X - focusFromCenter.X) * k),
            focusFromCenter.Y + ((focusToCenter.Y - focusFromCenter.Y) * k));
        Viewport.SetZoom(zoom);
        Viewport.PanX = (RenderSize.Width * 0.5) - (center.X * Viewport.Zoom);
        Viewport.PanY = (RenderSize.Height * 0.5) - (center.Y * Viewport.Zoom);
        state.NotifyViewportChanged();
        if (t >= 1) StopFocusAnimation();
    }

    private void StopFocusAnimation()
    {
        if (focusClock is null) return;
        focusClock = null;
        CompositionTarget.Rendering -= OnFocusFrame;
    }

    internal static Rect ItemBounds(BoardItem item) => new(item.X, item.Y, Math.Max(1, item.W), Math.Max(1, item.H));

    internal static Rect FrameRect(BoardFrame frame) => new(frame.X, frame.Y, Math.Max(1, frame.W), Math.Max(1, frame.H));

    /// A card's bounds turned with it, plus room for what painters draw around it (shadow, badges).
    private static Rect ItemCullBounds(BoardItem item)
    {
        Rect r = ItemBounds(item);
        if (item.Rotation % 360 != 0)
        {
            double radius = 0.5 * Math.Sqrt((r.Width * r.Width) + (r.Height * r.Height));
            double cx = r.X + (r.Width * 0.5), cy = r.Y + (r.Height * 0.5);
            r = new Rect(cx - radius, cy - radius, radius * 2, radius * 2);
        }
        r.Inflate(24, 24);
        return r;
    }

    /// A frame plus its title above it.
    private static Rect FrameCullBounds(BoardFrame frame)
    {
        Rect r = FrameRect(frame);
        return new Rect(r.X - 8, r.Y - 48, r.Width + 16, r.Height + 56);
    }

    private static Rect StrokeBounds(BoardStroke stroke)
    {
        if (stroke.Points.Count == 0) return Rect.Empty;
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (var p in stroke.Points)
        {
            minX = Math.Min(minX, p.X);
            minY = Math.Min(minY, p.Y);
            maxX = Math.Max(maxX, p.X);
            maxY = Math.Max(maxY, p.Y);
        }
        double pad = Math.Max(2, stroke.Width) + (stroke.Tool == StrokeTool.Arrow ? 16 : 2);
        return new Rect(minX - pad, minY - pad, (maxX - minX) + (pad * 2), (maxY - minY) + (pad * 2));
    }

    private static Rect StampBounds(BoardStamp stamp)
    {
        var r = new Rect(stamp.X, stamp.Y, Math.Max(1, stamp.W), Math.Max(1, stamp.H));
        r.Inflate(Math.Max(r.Width, r.Height) * 0.25, Math.Max(r.Width, r.Height) * 0.25);
        return r;
    }

    /// The pin and its bubble, which painters may open beside it.
    private static Rect CommentBounds(BoardPinComment comment) => new(comment.X - 40, comment.Y - 48, 380, 260);

    private static Color ParseColor(string? hex, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        try
        {
            return ColorConverter.ConvertFromString(hex) is Color c ? c : fallback;
        }
        catch (Exception e) when (e is FormatException or NotSupportedException)
        {
            return fallback;
        }
    }

    private static Color WithAlpha(Color c, byte alpha) => Color.FromArgb(alpha, c.R, c.G, c.B);

    private static long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    private static SolidColorBrush Frozen(Color c)
    {
        var brush = new SolidColorBrush(c);
        brush.Freeze();
        return brush;
    }

    private static Pen FrozenPen(Color c, double thickness, DashStyle? dash = null)
    {
        var pen = new Pen(Frozen(c), thickness);
        if (dash is not null) pen.DashStyle = dash;
        pen.Freeze();
        return pen;
    }

    /// The overlay's brushes and pens for the current colours, frozen.
    private sealed class Ink(BoardCanvasColors c)
    {
        public SolidColorBrush Ground { get; } = Frozen(c.Ground);

        public SolidColorBrush Clear { get; } = Frozen(WithAlpha(c.Ground, 0));

        public SolidColorBrush Dot { get; } = Frozen(c.DotGrid);

        public SolidColorBrush SelectionFill { get; } = Frozen(c.SelectionFill);

        public Pen SelectionPen { get; } = FrozenPen(c.SelectionStroke, 1);

        public SolidColorBrush HandleFill { get; } = Frozen(c.CardBg);

        public Pen HandlePen { get; } = FrozenPen(c.SelectionStroke, 1.25);

        public Pen DashPen { get; } = FrozenPen(c.SelectionStroke, 1.25, new DashStyle([4, 3], 0));

        public SolidColorBrush FramePreviewFill { get; } = Frozen(c.FrameBg);

        public SolidColorBrush LaserGlow { get; } = Frozen(WithAlpha(c.Danger, 0x55));

        public SolidColorBrush LaserCore { get; } = Frozen(c.Danger);

        public Pen CursorOutline { get; } = FrozenPen(c.Ground, 1.2);

        public SolidColorBrush PeerText { get; } = Frozen(c.PeerBadgeText);

        public SolidColorBrush PillFill { get; } = Frozen(c.Accent);

        public Pen PillEdge { get; } = FrozenPen(WithAlpha(c.Ground, 0x66), 1);

        public SolidColorBrush PillText { get; } = Frozen(Color.FromRgb(0xFA, 0xFA, 0xFB));
    }
}
