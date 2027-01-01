using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Board.Host;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// The surface's input: pan and zoom, select, move, resize and split, the drawing and placing tools, the eraser and the
/// laser, the keys, and what is dropped onto the board (a chat bubble or files).
internal sealed partial class WpfBoardSurface
{
    /// Screen pixels the pointer moves before a press becomes a drag.
    private const double DragThreshold = 3;

    /// Screen pixels around a handle, a divider or a stroke that still hit it.
    private const double HandleHit = 6, DividerHit = 6, StrokeHit = 7, CommentHit = 16;

    /// Below this the colours under a picture are too small to press.
    private const double SwatchLeastZoom = 0.4;

    /// Smallest card side a resize leaves, in board units.
    private const double MinCardSide = 40;

    private const double LaserFadeMs = 900;

    private const long CursorSendMs = 50;

    /// A stamp's side in board units: a click's, and the least and most a drag of the stamp tool gives.
    private const double StampSide = 72, MinStampSide = 24, MaxStampSide = 1200;

    private static string DropOnCardHint => Bloom.Core.Lang.Tr("놓아서 카드에 핀 코멘트 부착", "Drop to attach pin comment to card");
    private static string DropOnBoardHint => Bloom.Core.Lang.Tr("놓아서 포스트잇/노트 생성", "Drop to create sticky or note");
    private static string DropLiveCardHint => Bloom.Core.Lang.Tr("놓아서 보드로 보내기", "Drop to send to board");
    private static string DropFilesHint => Bloom.Core.Lang.Tr("놓아서 이미지와 파일 카드 추가", "Drop to add image and file cards");
    private static string NewNoteTitle => Bloom.Core.Lang.Tr("새 노트", "New note");
    private static string NewFrameTitle => Bloom.Core.Lang.Tr("새 프레임", "New frame");
    private static string TypoSample => Bloom.Core.Lang.Tr("가나다라마바사 Aa Bb 123", "The quick brown fox Aa Bb 123");

    private readonly HashSet<string> movingIds = new(StringComparer.Ordinal);
    private readonly List<string> moveCandidates = [];
    private readonly List<StrokePoint> drawPoints = [];
    private readonly HashSet<string> erasedStrokes = new(StringComparer.Ordinal);
    private readonly HashSet<string> erasedStamps = new(StringComparer.Ordinal);
    private readonly List<BoardLaserDot> laserDots = [];
    private int laserStroke; // the press the laser's dots belong to (BoardLaserDot.Stroke)

    private DragMode drag;
    private MouseButton dragButton;
    private Point downScreen, downWorld, lastScreen;
    private bool dragStarted, shiftOnDown, spaceHeld;
    private string? movingFrameId;
    private Vector moveDelta;
    private string? clickedItemId;
    private bool clickedWasSelected;
    private int resizeHandle = -1;
    private Rect resizeOrigin;
    private BoardItem? ghost;
    private BoardStroke? previewStroke;
    private BoardStamp? previewStamp; // the stamp a drag of the stamp tool is sizing
    private BoardTool placeTool;
    private DispatcherTimer? laserTimer;
    private MarkupRef? selectedMarkup;
    private bool selectingMarkup;
    private string? dropHint;

    /// A drag on the board started or ended (a card moved or resized, the view panned, a line drawn): what floats
    /// beside the selection keeps out of the way meanwhile.
    public event Action? DragChanged;

    /// A drag is under way: the pointer went past DragThreshold with the button down.
    public bool Dragging => dragStarted;
    private Point dropHintScreen;
    private long cursorSentAt;

    private enum DragMode
    {
        None,
        Pan,
        Marquee,
        Move,
        Resize,
        Split,
        Draw,
        Frame,
        Laser,
        Erase,
        Place,
        Comment,
    }

    private static bool Shift => (Keyboard.Modifiers & ModifierKeys.Shift) != 0;

    private static bool Ctrl => (Keyboard.Modifiers & ModifierKeys.Control) != 0;

    private static bool Alt => (Keyboard.Modifiers & ModifierKeys.Alt) != 0;

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        if (disposed || drag != DragMode.None) return;
        Focus();
        travel.Stop();
        Point screen = e.GetPosition(this);
        Point world = ScreenToWorld(screen);
        downScreen = lastScreen = screen;
        downWorld = world;
        dragStarted = false;
        shiftOnDown = Shift || Ctrl; // Ctrl adds to and takes from the selection as Shift does

        if (Connecting)
        {
            swallowRightUp = e.ChangedButton == MouseButton.Right; // ending 연결 with the right button opens no menu
            FinishConnect(e.ChangedButton, world);
            e.Handled = true;
            return;
        }

        // Ctrl+click with any other tool: back to Select, and this press selects as a plain click of Select would
        if (e.ChangedButton == MouseButton.Left && Ctrl && !spaceHeld && state.Tool != BoardTool.Select)
        {
            state.SetTool(BoardTool.Select);
            shiftOnDown = Shift;
        }

        if (e.ChangedButton == MouseButton.Middle || (e.ChangedButton == MouseButton.Left && (spaceHeld || state.Tool == BoardTool.Hand)))
        {
            Begin(DragMode.Pan, e);
            return;
        }
        if (e.ChangedButton != MouseButton.Left) return;
        if (e.ClickCount == 2 && state.Tool == BoardTool.Select && OpenAt(screen, world))
        {
            e.Handled = true;
            return;
        }
        switch (state.Tool)
        {
            case BoardTool.Select:
                BeginSelect(screen, world, e);
                break;
            case BoardTool.Pen or BoardTool.Highlighter or BoardTool.Line or BoardTool.Arrow or BoardTool.Rect or BoardTool.Ellipse:
                drawPoints.Clear();
                previewStroke = null;
                AddDrawPoints(e, world);
                Begin(DragMode.Draw, e);
                break;
            case BoardTool.Eraser:
                Begin(DragMode.Erase, e);
                EraseAt(world);
                break;
            case BoardTool.Laser:
                Begin(DragMode.Laser, e);
                laserStroke++;
                AddLaserDot(new BoardLaserDot(world.X, world.Y, NowMs(), laserStroke, ""));
                PublishCursor(world, now: true); // the guests' trail starts where this one does
                break;
            case BoardTool.Frame:
                Begin(DragMode.Frame, e);
                break;
            case BoardTool.Sticky or BoardTool.Stamp or BoardTool.PinComment or BoardTool.Markdown or BoardTool.Typo:
                placeTool = state.Tool;
                Begin(DragMode.Place, e);
                break;
            default:
                break;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (disposed) return;
        Point screen = e.GetPosition(this);
        Point world = ScreenToWorld(screen);
        PublishCursor(world);
        if (drag == DragMode.None)
        {
            if (Connecting) MoveConnect(screen);
            else UpdateHover(screen, world);
            return;
        }
        if (!dragStarted && (screen - downScreen).Length >= DragThreshold)
        {
            dragStarted = true;
            OnDragStarted();
        }
        switch (drag)
        {
            case DragMode.Pan:
                Viewport.PanX += screen.X - lastScreen.X;
                Viewport.PanY += screen.Y - lastScreen.Y;
                state.NotifyViewportChanged();
                break;
            case DragMode.Move:
                if (dragStarted) moveDelta = world - downWorld;
                break;
            case DragMode.Resize:
                if (dragStarted) ApplyResize(world);
                break;
            case DragMode.Split:
                if (ghost?.Compare is { } compare && ghost.W > 0) compare.SplitRatio = Math.Clamp((world.X - ghost.X) / ghost.W, 0.02, 0.98);
                break;
            case DragMode.Draw:
                AddDrawPoints(e, world);
                break;
            case DragMode.Laser:
                AddLaserDot(new BoardLaserDot(world.X, world.Y, NowMs(), laserStroke, ""));
                break;
            case DragMode.Erase:
                EraseAt(world);
                break;
            case DragMode.Place:
                if (dragStarted && placeTool == BoardTool.Stamp) previewStamp = StampIn(downWorld, world);
                break;
            case DragMode.Comment:
                if (dragStarted) DragComment(world);
                break;
            default:
                break;
        }
        lastScreen = screen;
        RequestOverlay();
    }

    /// The host's pointer shown to a shared board's guests, 20 times a second at most (`now`: at once, a laser press),
    /// with the laser's press while it is down so their screens draw its trail too.
    private void PublishCursor(Point world, bool now = false)
    {
        long tick = Environment.TickCount64;
        if ((!now && tick - cursorSentAt < CursorSendMs) || state.Manager.GetShare(state.BoardId) is not { } share) return;
        cursorSentAt = tick;
        share.PublishCursor(new BoardPointer(world.X, world.Y, drag == DragMode.Laser ? laserStroke : null));
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.ChangedButton == MouseButton.Right && drag == DragMode.None && !disposed)
        {
            if (swallowRightUp) swallowRightUp = false;
            else OpenContextMenu(e.GetPosition(this));
            e.Handled = true;
            return;
        }
        if (drag == DragMode.None || e.ChangedButton != dragButton) return;
        Point world = ScreenToWorld(e.GetPosition(this));
        DragMode mode = drag;
        drag = DragMode.None;
        if (IsMouseCaptured) ReleaseMouseCapture();
        try
        {
            Commit(mode, world);
        }
        catch (Exception ex)
        {
            Log.Error("board input", ex);
        }
        finally
        {
            ResetDrag();
            UpdateCursor();
            Invalidate();
        }
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (drag == DragMode.None) return;
        drag = DragMode.None;
        ResetDrag();
        UpdateCursor();
        Invalidate();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (hoveredItemId is null) return;
        hoveredItemId = null;
        Invalidate();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if (disposed) return;
        WheelBoard(e);
    }

    /// The wheel zooms about the pointer; with Shift it pans sideways, with Alt up and down.
    private void WheelBoard(MouseWheelEventArgs e)
    {
        if (Shift || Alt)
        {
            travel.Stop();
            if (Shift) Viewport.PanX += e.Delta * 0.6;
            else Viewport.PanY += e.Delta * 0.6;
            state.NotifyViewportChanged();
        }
        else travel.Wheel(e.GetPosition(this), e.Delta);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (disposed || e.Handled) return;
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (LeaveKeyToLiveCard(e, key))
        {
            e.Handled = key == Key.Escape;
            return;
        }
        if (key == Key.ImeProcessed && e.ImeProcessedKey == Key.Space) key = Key.Space;
        e.Handled = HandleKey(key);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (!spaceHeld || (e.Key != Key.Space && e.ImeProcessedKey != Key.Space)) return;
        ReleaseSpace();
        e.Handled = true;
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        // Switching windows or tabbing away sends the release to the new focus, not the board.
        if (spaceHeld) ReleaseSpace();
    }

    private void ReleaseSpace()
    {
        spaceHeld = false;
        if (!disposed) UpdateCursor();
    }

    protected override void OnDragEnter(DragEventArgs e)
    {
        base.OnDragEnter(e);
        UpdateDrop(e);
    }

    protected override void OnDragOver(DragEventArgs e)
    {
        base.OnDragOver(e);
        UpdateDrop(e);
    }

    protected override void OnDragLeave(DragEventArgs e)
    {
        base.OnDragLeave(e);
        ClearDropHint();
    }

    protected override void OnDrop(DragEventArgs e)
    {
        base.OnDrop(e);
        if (disposed) return;
        Point world = ScreenToWorld(e.GetPosition(this));
        try
        {
            if (e.Data.GetDataPresent(BoardChatDragPayload.DragFormat) && e.Data.GetData(BoardChatDragPayload.DragFormat) is BoardChatDragPayload payload)
            {
                if (payload.CanDropOn(state.BoardId)) Focus();
                e.Effects = state.DropChatMessageAt(payload, world.X, world.Y, HitItem(world)?.Id).Length > 0 ? DragDropEffects.Copy : DragDropEffects.None;
            }
            else if (e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } paths)
            {
                Focus();
                ImportFiles(paths, world);
                e.Effects = DragDropEffects.Copy;
            }
        }
        catch (Exception ex)
        {
            Log.Error("board drop", ex);
        }
        finally
        {
            ClearDropHint();
        }
        e.Handled = true;
    }

    /// Called from the state's SelectionChanged: a stroke or stamp picked here stays picked only while the state's own
    /// selection is what this surface left it as.
    private void OnStateSelectionChanged()
    {
        if (!selectingMarkup) selectedMarkup = null;
    }

    private void ForgetMissingMarkup()
    {
        if (selectedMarkup is { } mark && MarkupBounds(mark) is null) selectedMarkup = null;
    }

    private void DisposeInput()
    {
        if (laserTimer is not null)
        {
            laserTimer.Stop();
            laserTimer.Tick -= OnLaserTick;
            laserTimer = null;
        }
        laserDots.Clear();
        drag = DragMode.None;
        ResetDrag();
        if (IsMouseCaptured) ReleaseMouseCapture();
    }

    private void Begin(DragMode mode, MouseButtonEventArgs e)
    {
        drag = mode;
        dragButton = e.ChangedButton;
        CaptureMouse();
        e.Handled = true;
        UpdateCursor();
    }

    private void ResetDrag()
    {
        movingIds.Clear();
        moveCandidates.Clear();
        movingFrameId = null;
        moveDelta = default;
        clickedItemId = null;
        clickedWasSelected = false;
        resizeHandle = -1;
        ghost = null;
        drawPoints.Clear();
        previewStroke = null;
        previewStamp = null;
        erasedStrokes.Clear();
        erasedStamps.Clear();
        ResetCommentDrag();
        bool wasDragging = dragStarted;
        dragStarted = false;
        SyncUiInput(); // the drag is over (Esc and a tool switch end it without a mouse up): live cards take input again
        if (wasDragging) DragChanged?.Invoke();
    }

    /// A tool switch mid-drag drops what was being drawn.
    private void CancelToolDrag()
    {
        if (drag is DragMode.None or DragMode.Pan) return;
        drag = DragMode.None;
        if (IsMouseCaptured) ReleaseMouseCapture();
        ResetDrag();
    }

    private void OnDragStarted()
    {
        DragChanged?.Invoke();
        if (drag != DragMode.Move) return;
        movingIds.UnionWith(moveCandidates);
        sceneDirty = true; // the moved cards leave their layer for the overlay
    }

    /// The Select tool's press: a resize handle, a pin comment (drawn over the cards), a Compare card's divider, a card,
    /// a frame's title strip, a stroke or stamp, or the empty board (a marquee).
    private void BeginSelect(Point screen, Point world, MouseButtonEventArgs e)
    {
        if (ResizeTarget() is { } sized && HitHandle(screen, sized) is int handle)
        {
            resizeHandle = handle;
            resizeOrigin = ItemBounds(sized);
            ghost = BoardJson.Clone(sized);
            sceneDirty = true; // the card leaves its layer for the overlay while it is reshaped
            Begin(DragMode.Resize, e);
            return;
        }

        if (state.ShowMarkup && HitComment(screen) is { } comment)
        {
            BeginCommentDrag(comment, e);
            return;
        }

        var hit = HitItem(world);
        if (hit is { Kind: BoardItemKind.Compare, Locked: false, Compare: { Mode: CompareMode.Split } split }
            && Math.Abs(world.X - (hit.X + (hit.W * split.SplitRatio))) * Viewport.Zoom <= DividerHit)
        {
            ghost = BoardJson.Clone(hit);
            sceneDirty = true;
            Begin(DragMode.Split, e);
            return;
        }

        if (hit is not null)
        {
            bool selected = state.SelectedItemIds.Contains(hit.Id);
            clickedItemId = hit.Id;
            clickedWasSelected = selected;
            if (shiftOnDown)
            {
                var set = new HashSet<string>(state.SelectedItemIds, StringComparer.Ordinal);
                if (!set.Remove(hit.Id)) set.Add(hit.Id);
                state.SetSelection(set, set.Contains(hit.Id) ? hit.Id : state.PrimarySelectedId);
                if (!set.Contains(hit.Id))
                {
                    e.Handled = true;
                    return;
                }
            }
            else if (!selected)
                state.SetSelection([hit.Id], hit.Id);
            foreach (string id in state.SelectedItemIds)
                if (liveById.TryGetValue(id, out var item) && !item.Locked) moveCandidates.Add(id);
            Begin(DragMode.Move, e);
            return;
        }

        if (HitFrameTitle(world) is { } frame)
        {
            state.SelectFrame(frame.Id);
            movingFrameId = frame.Id;
            foreach (var item in liveItems)
                if (item.FrameId == frame.Id && !item.Locked) moveCandidates.Add(item.Id);
            Begin(DragMode.Move, e);
            return;
        }

        if (state.ShowMarkup && HitMarkup(world) is { } mark)
        {
            SelectMarkup(mark);
            e.Handled = true;
            return;
        }

        if (!shiftOnDown)
        {
            state.ClearSelection();
            selectedMarkup = null;
        }
        Begin(DragMode.Marquee, e);
    }

    private void SelectMarkup(MarkupRef mark)
    {
        selectingMarkup = true;
        try
        {
            state.ClearSelection();
        }
        finally
        {
            selectingMarkup = false;
        }
        selectedMarkup = mark;
        RequestOverlay();
    }

    /// A double-click: a sticky, a pin comment or a frame's name opens for editing, a Markdown card opens in 문서 보기, any
    /// other card is pinned or unpinned. A comment is drawn over the cards, so it is looked for first.
    private bool OpenAt(Point screen, Point world)
    {
        if (state.ShowMarkup && HitComment(screen) is { } comment)
        {
            state.SelectComment(comment.Id);
            state.RequestEditComment(comment.Id);
            return true;
        }
        if (HitItem(world) is { } item)
        {
            if (item.Kind == BoardItemKind.Sticky)
            {
                state.RequestEditItem(item.Id);
                return true;
            }
            if (item.Kind == BoardItemKind.Markdown)
            {
                state.RequestOpenInDocView(item.Id);
                return true;
            }
            // any other card: pinned in place, or its pin taken out (the work card's 고정, one Ctrl+Z step)
            bool pin = !item.Locked;
            state.ApplyOps([state.Session.Ops.SetField(item.Id, "locked", pin, BoardOpFactory.NewBatchId())]);
            state.Tell(pin ? Tr("카드를 고정했습니다.", "Card pinned.") : Tr("카드 고정을 해제했습니다.", "Card unpinned."));
            return true;
        }
        if (HitFrameTitle(world) is { } frame)
        {
            state.SelectFrame(frame.Id);
            state.RequestEditFrame(frame.Id);
            return true;
        }
        return false;
    }

    private void Commit(DragMode mode, Point world)
    {
        switch (mode)
        {
            case DragMode.Marquee:
                CommitMarquee(world);
                break;
            case DragMode.Move:
                CommitMove();
                break;
            case DragMode.Resize:
                CommitResize();
                break;
            case DragMode.Split:
                CommitSplit();
                break;
            case DragMode.Draw:
                CommitStroke();
                break;
            case DragMode.Frame:
                CommitFrame(world);
                break;
            case DragMode.Erase:
                CommitErase();
                break;
            case DragMode.Place:
                if (dragStarted && placeTool == BoardTool.Stamp) PlaceStamp(StampIn(downWorld, world));
                else Place(placeTool, downWorld);
                break;
            case DragMode.Comment:
                CommitCommentMove(world);
                break;
            default:
                break;
        }
    }

    private void CommitMarquee(Point world)
    {
        if (!dragStarted) return;
        var area = new Rect(downWorld, world);
        var ids = new List<string>();
        if (shiftOnDown) ids.AddRange(state.SelectedItemIds);
        foreach (var item in liveItems)
            if (area.IntersectsWith(ItemBounds(item)) && !ids.Contains(item.Id)) ids.Add(item.Id);
        if (ids.Count == 0) return;
        state.SetSelection(ids, state.PrimarySelectedId ?? ids[^1]);
    }

    /// The dragged cards (and the frame they were dragged by) written at their new place in one batch; a card dropped
    /// into or out of a frame joins or leaves it; markup stuck to a card moves with it.
    private void CommitMove()
    {
        if (!dragStarted)
        {
            if (clickedItemId is not { } clicked || shiftOnDown) return;
            if (clickedWasSelected) state.SetSelection([clicked], clicked);
            if (SwatchAt(downWorld) is { } hex) state.Tell(Launch.Copied(Launch.Copy(hex), Tr($"{hex} 복사 완료", $"{hex} copied")));
            return;
        }
        Vector delta = moveDelta;
        if (delta.LengthSquared < 1e-9 || (movingIds.Count == 0 && movingFrameId is null)) return;
        var ops = new List<BoardOp>();
        string batch = BoardOpFactory.NewBatchId();
        var factory = state.Session.Ops;
        BoardFrame? movedFrame = movingFrameId is null ? null : state.Doc.Frames.Find(f => f.Id == movingFrameId);
        if (movedFrame is not null)
        {
            ops.Add(factory.SetField(movedFrame.Id, "x", movedFrame.X + delta.X, batch));
            ops.Add(factory.SetField(movedFrame.Id, "y", movedFrame.Y + delta.Y, batch));
        }
        foreach (string id in movingIds)
        {
            if (!liveById.TryGetValue(id, out var item)) continue;
            double x = item.X + delta.X, y = item.Y + delta.Y;
            ops.Add(factory.SetField(id, "x", x, batch));
            ops.Add(factory.SetField(id, "y", y, batch));
            if (movedFrame is null)
            {
                string? into = FrameAt(new Point(x + (item.W * 0.5), y + (item.H * 0.5)))?.Id;
                if (into != item.FrameId) ops.Add(factory.SetField<string?>(id, "frameId", into, batch));
            }
        }
        AddAttachedMoves(ops, movingIds, delta, batch);
        movingIds.Clear();
        movingFrameId = null;
        state.ApplyOps(ops);
    }

    /// Strokes and stamps stuck to the moved cards, and comments pinned to them, keep their place on the card.
    private void AddAttachedMoves(List<BoardOp> ops, IReadOnlySet<string> moved, Vector delta, string batch)
    {
        var doc = state.Doc;
        var factory = state.Session.Ops;
        foreach (var stroke in doc.Strokes)
        {
            if (stroke.AttachedToItemId is not { } owner || !moved.Contains(owner)) continue;
            var points = stroke.Points.Select(p => new StrokePoint(p.X + delta.X, p.Y + delta.Y, p.P)).ToList();
            ops.Add(factory.SetField(stroke.Id, "points", points, batch));
        }
        foreach (var stamp in doc.Stamps)
        {
            if (stamp.AttachedToItemId is not { } owner || !moved.Contains(owner)) continue;
            ops.Add(factory.SetField(stamp.Id, "x", stamp.X + delta.X, batch));
            ops.Add(factory.SetField(stamp.Id, "y", stamp.Y + delta.Y, batch));
        }
        foreach (var comment in doc.Comments)
        {
            if (comment.TargetItemId is not { } owner || !moved.Contains(owner)) continue;
            ops.Add(factory.SetField(comment.Id, "x", comment.X + delta.X, batch));
            ops.Add(factory.SetField(comment.Id, "y", comment.Y + delta.Y, batch));
        }
    }

    /// The ghost's new edges from the handle dragged; images and Compare cards keep their shape at the corners (Shift
    /// frees them), other cards are free (Shift keeps the shape).
    private void ApplyResize(Point world)
    {
        if (ghost is null || resizeHandle < 0) return;
        Rect o = resizeOrigin;
        Vector d = world - downWorld;
        bool left = resizeHandle is 0 or 6 or 7, right = resizeHandle is 2 or 3 or 4;
        bool top = resizeHandle is 0 or 1 or 2, bottom = resizeHandle is 4 or 5 or 6;
        double l = o.Left + (left ? d.X : 0), r = o.Right + (right ? d.X : 0);
        double t = o.Top + (top ? d.Y : 0), b = o.Bottom + (bottom ? d.Y : 0);
        if (r - l < MinCardSide)
        {
            if (left) l = r - MinCardSide;
            else r = l + MinCardSide;
        }
        if (b - t < MinCardSide)
        {
            if (top) t = b - MinCardSide;
            else b = t + MinCardSide;
        }
        bool corner = resizeHandle is 0 or 2 or 4 or 6;
        bool keepShape = ghost.Kind is BoardItemKind.Image or BoardItemKind.Compare ? !Shift : Shift;
        if (corner && keepShape && o.Width > 0 && o.Height > 0)
        {
            double scale = Math.Max((r - l) / o.Width, (b - t) / o.Height);
            double w = Math.Max(MinCardSide, o.Width * scale), h = Math.Max(MinCardSide, o.Height * scale);
            if (left) l = r - w;
            else r = l + w;
            if (top) t = b - h;
            else b = t + h;
        }
        ghost.X = l;
        ghost.Y = t;
        ghost.W = r - l;
        ghost.H = b - t;
    }

    private void CommitResize()
    {
        if (!dragStarted || ghost is null || !liveById.TryGetValue(ghost.Id, out var item)) return;
        if (ghost.X == item.X && ghost.Y == item.Y && ghost.W == item.W && ghost.H == item.H) return;
        var shaped = ghost;
        string batch = BoardOpFactory.NewBatchId();
        var factory = state.Session.Ops;
        ghost = null;
        state.ApplyOps([
            factory.SetField(item.Id, "x", shaped.X, batch),
            factory.SetField(item.Id, "y", shaped.Y, batch),
            factory.SetField(item.Id, "w", shaped.W, batch),
            factory.SetField(item.Id, "h", shaped.H, batch),
        ]);
    }

    private void CommitSplit()
    {
        if (ghost?.Compare is not { } compare || !liveById.TryGetValue(ghost.Id, out var item) || item.Compare is null) return;
        if (Math.Abs(compare.SplitRatio - item.Compare.SplitRatio) < 1e-4) return;
        double ratio = compare.SplitRatio;
        ghost = null;
        state.ApplyOps([state.Session.Ops.SetField(item.Id, "compare.splitRatio", ratio, BoardOpFactory.NewBatchId())]);
    }

    private void AddDrawPoints(MouseEventArgs e, Point world)
    {
        if (StrokeToolOf(state.Tool) is not { } tool) return;
        if (IsShape(tool))
        {
            if (drawPoints.Count == 0)
            {
                drawPoints.Add(new StrokePoint(world.X, world.Y, 0.5));
                return;
            }
            Point end = Constrain(new Point(drawPoints[0].X, drawPoints[0].Y), world, tool);
            var p = new StrokePoint(end.X, end.Y, 0.5);
            if (drawPoints.Count == 1) drawPoints.Add(p);
            else drawPoints[1] = p;
        }
        else if (e.StylusDevice is { } stylus)
        {
            foreach (var sp in stylus.GetStylusPoints(this))
            {
                Point w = ScreenToWorld(new Point(sp.X, sp.Y));
                AddFreehandPoint(w, sp.PressureFactor);
            }
        }
        else AddFreehandPoint(world, 0.5);
        previewStroke = MakeStroke(tool, previewStroke?.Id ?? BoardOpFactory.NewId());
    }

    private void AddFreehandPoint(Point world, double pressure)
    {
        if (drawPoints.Count > 0)
        {
            var last = drawPoints[^1];
            double dx = world.X - last.X, dy = world.Y - last.Y;
            if (((dx * dx) + (dy * dy)) * Viewport.Zoom * Viewport.Zoom < 0.25) return;
        }
        drawPoints.Add(new StrokePoint(world.X, world.Y, Math.Clamp(pressure, 0, 1)));
    }

    /// Shift: lines and arrows snap to 45°, rectangles and ellipses become squares and circles.
    private static Point Constrain(Point start, Point end, StrokeTool tool)
    {
        if (!Shift) return end;
        double dx = end.X - start.X, dy = end.Y - start.Y;
        if (tool is StrokeTool.Rect or StrokeTool.Ellipse)
        {
            double side = Math.Max(Math.Abs(dx), Math.Abs(dy));
            return new Point(start.X + (Math.Sign(dx == 0 ? 1 : dx) * side), start.Y + (Math.Sign(dy == 0 ? 1 : dy) * side));
        }
        double angle = Math.Round(Math.Atan2(dy, dx) / (Math.PI / 4)) * (Math.PI / 4);
        double length = Math.Sqrt((dx * dx) + (dy * dy));
        return new Point(start.X + (Math.Cos(angle) * length), start.Y + (Math.Sin(angle) * length));
    }

    private BoardStroke MakeStroke(StrokeTool tool, string id)
    {
        bool marker = tool == StrokeTool.Highlighter;
        return new BoardStroke
        {
            Id = id,
            Tool = tool,
            ColorHex = state.ActiveStrokeColorHex,
            Width = marker ? Math.Max(8, state.ActiveStrokeWidth * 4) : state.ActiveStrokeWidth,
            Opacity = marker ? 0.35 : 1,
            Points = [.. drawPoints],
            CreatedAt = NowMs(),
        };
    }

    /// The stroke written (pen strokes thinned); stuck to a card when it starts and ends on the same one.
    private void CommitStroke()
    {
        if (StrokeToolOf(state.Tool) is not { } tool || drawPoints.Count == 0) return;
        if (IsShape(tool))
        {
            if (drawPoints.Count < 2) return;
            double dx = drawPoints[1].X - drawPoints[0].X, dy = drawPoints[1].Y - drawPoints[0].Y;
            if (Math.Sqrt((dx * dx) + (dy * dy)) * Viewport.Zoom < 4) return;
        }
        else if (drawPoints.Count == 1)
        {
            var only = drawPoints[0];
            drawPoints.Add(new StrokePoint(only.X + 0.01, only.Y + 0.01, only.P)); // a click leaves a dot
        }
        var stroke = MakeStroke(tool, previewStroke?.Id ?? BoardOpFactory.NewId());
        if (!IsShape(tool)) stroke = stroke.Simplify(0.6 / Viewport.Zoom);
        var first = stroke.Points[0];
        var last = stroke.Points[^1];
        var owner = HitItem(new Point(first.X, first.Y));
        if (owner is not null && HitItem(new Point(last.X, last.Y))?.Id == owner.Id) stroke.AttachedToItemId = owner.Id;
        previewStroke = null;
        state.ApplyOps([state.Session.Ops.UpsertStroke(stroke, BoardOpFactory.NewBatchId())]);
    }

    private static StrokeTool? StrokeToolOf(BoardTool tool) => tool switch
    {
        BoardTool.Pen => StrokeTool.Pen,
        BoardTool.Highlighter => StrokeTool.Highlighter,
        BoardTool.Line => StrokeTool.Line,
        BoardTool.Arrow => StrokeTool.Arrow,
        BoardTool.Rect => StrokeTool.Rect,
        BoardTool.Ellipse => StrokeTool.Ellipse,
        _ => null,
    };

    private static bool IsShape(StrokeTool tool) => tool is StrokeTool.Line or StrokeTool.Arrow or StrokeTool.Rect or StrokeTool.Ellipse;

    /// The eraser takes every stroke and stamp it passes over; they leave the view at once and go in one batch on release.
    private void EraseAt(Point world)
    {
        if (!state.ShowMarkup) return;
        double tolerance = StrokeHit / Viewport.Zoom;
        bool changed = false;
        var doc = state.Doc;
        for (int i = doc.Stamps.Count - 1; i >= 0; i--)
        {
            var stamp = doc.Stamps[i];
            if (!erasedStamps.Contains(stamp.Id) && BoardMarkupPainter.HitsStamp(stamp, world)) changed |= erasedStamps.Add(stamp.Id);
        }
        for (int i = doc.Strokes.Count - 1; i >= 0; i--)
        {
            var stroke = doc.Strokes[i];
            if (!erasedStrokes.Contains(stroke.Id) && StrokeDistance(stroke, world) <= tolerance + (stroke.Width * 0.5)) changed |= erasedStrokes.Add(stroke.Id);
        }
        if (changed) Invalidate();
    }

    private void CommitErase()
    {
        if (erasedStrokes.Count == 0 && erasedStamps.Count == 0) return;
        string batch = BoardOpFactory.NewBatchId();
        var factory = state.Session.Ops;
        var ops = new List<BoardOp>();
        foreach (string id in erasedStrokes) ops.Add(factory.Delete(BoardEntityKind.Stroke, id, batch));
        foreach (string id in erasedStamps) ops.Add(factory.Delete(BoardEntityKind.Stamp, id, batch));
        if (selectedMarkup is { } mark && (erasedStrokes.Contains(mark.Id) || erasedStamps.Contains(mark.Id))) selectedMarkup = null;
        erasedStrokes.Clear();
        erasedStamps.Clear();
        state.ApplyOps(ops);
    }

    /// A guest's laser dot (BoardUiState.RemoteLaserDot): into the same fading trails as this board's own.
    private void OnRemoteLaserDot(BoardLaserDot dot)
    {
        if (!disposed) AddLaserDot(dot);
    }

    private void AddLaserDot(BoardLaserDot dot)
    {
        laserDots.Add(dot);
        if (laserTimer is null)
        {
            laserTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
            laserTimer.Tick += OnLaserTick;
        }
        if (!laserTimer.IsEnabled) laserTimer.Start();
        RequestOverlay();
    }

    /// The laser's trail fades on its own; the timer stops once the last dot is gone.
    private void OnLaserTick(object? sender, EventArgs e)
    {
        long now = NowMs();
        laserDots.RemoveAll(d => now - d.CreatedMs > LaserFadeMs);
        if (laserDots.Count == 0 && drag != DragMode.Laser) laserTimer?.Stop();
        RequestOverlay();
    }

    /// A frame drawn by dragging (or 640 × 400 around a click); the cards wholly inside it join it.
    private void CommitFrame(Point world)
    {
        Rect area = new(downWorld, world);
        double minSide = 24 / Viewport.Zoom;
        if (!dragStarted || area.Width < minSide || area.Height < minSide) area = new Rect(downWorld.X - 320, downWorld.Y - 200, 640, 400);
        var frame = new BoardFrame
        {
            Id = BoardOpFactory.NewId(),
            Title = NewFrameTitle,
            X = area.X,
            Y = area.Y,
            W = area.Width,
            H = area.Height,
            CreatedAt = NowMs(),
        };
        string batch = BoardOpFactory.NewBatchId();
        var factory = state.Session.Ops;
        var ops = new List<BoardOp> { factory.UpsertFrame(frame, batch) };
        foreach (var item in liveItems)
            if (area.Contains(ItemBounds(item))) ops.Add(factory.SetField<string?>(item.Id, "frameId", frame.Id, batch));
        state.ApplyOps(ops);
        state.SelectFrame(frame.Id);
        state.SetTool(BoardTool.Select);
        state.RequestEditFrame(frame.Id);
    }

    /// A click with a placing tool: a sticky, a Markdown note or a type card (then back to Select), a stamp (the tool
    /// stays for the next), or a pin comment (on the card under it, when there is one).
    private void Place(BoardTool tool, Point world)
    {
        switch (tool)
        {
            case BoardTool.Sticky:
                PlaceCard(BoardItemKind.Sticky, world);
                break;
            case BoardTool.Markdown:
                PlaceCard(BoardItemKind.Markdown, world);
                break;
            case BoardTool.Typo:
                PlaceCard(BoardItemKind.Typo, world);
                break;
            case BoardTool.Stamp:
                PlaceStamp(world);
                break;
            case BoardTool.PinComment:
                PlaceComment(world);
                break;
            default:
                break;
        }
    }

    private void PlaceCard(BoardItemKind kind, Point world)
    {
        long now = NowMs();
        var item = BoardItem.Create(kind, now);
        if (kind == BoardItemKind.Sticky)
        {
            item.W = 200;
            item.H = 200;
            item.Sticky!.ColorSlot = state.ActiveStickyColor;
        }
        else if (kind == BoardItemKind.Markdown)
        {
            item.W = NoteWidth;
            item.H = NoteHeight;
            item.Markdown!.Title = NewNoteTitle;
        }
        else if (kind == BoardItemKind.Typo)
        {
            item.W = 360;
            item.H = 180;
            item.Typo!.FontFamily = "Segoe UI";
            item.Typo.SampleText = TypoSample;
        }
        item.X = world.X - (item.W * 0.5);
        item.Y = world.Y - (item.H * 0.5);
        item.Z = state.NextZ();
        item.FrameId = FrameAt(world)?.Id;
        state.ApplyOps([state.Session.Ops.UpsertItem(item, BoardOpFactory.NewBatchId())]);
        state.SetTool(BoardTool.Select);
        bool edit = kind is BoardItemKind.Sticky or BoardItemKind.Markdown;
        state.SetSelection([item.Id], item.Id);
        if (edit) state.RequestEditItem(item.Id);
    }

    /// A click of the stamp tool: a stamp of the usual size centred on the click.
    private void PlaceStamp(Point world) =>
        PlaceStamp(StampAt(new Rect(world.X - (StampSide * 0.5), world.Y - (StampSide * 0.5), StampSide, StampSide), world));

    private void PlaceStamp(BoardStamp stamp) => state.ApplyOps([state.Session.Ops.UpsertStamp(stamp, BoardOpFactory.NewBatchId())]);

    /// A press and drag of the stamp tool: a square from the press to the pointer, MinStampSide to MaxStampSide wide,
    /// stuck to the card under the press.
    private BoardStamp StampIn(Point from, Point to)
    {
        double side = Math.Clamp(Math.Max(Math.Abs(to.X - from.X), Math.Abs(to.Y - from.Y)), MinStampSide, MaxStampSide);
        double x = to.X < from.X ? from.X - side : from.X;
        double y = to.Y < from.Y ? from.Y - side : from.Y;
        return StampAt(new Rect(x, y, side, side), from);
    }

    private BoardStamp StampAt(Rect area, Point anchor) => new()
    {
        Id = previewStamp?.Id ?? BoardOpFactory.NewId(),
        StampKind = state.ActiveStampKind,
        X = area.X,
        Y = area.Y,
        W = area.Width,
        H = area.Height,
        AttachedToItemId = HitItem(anchor)?.Id,
        CreatedAt = NowMs(),
    };

    private void PlaceComment(Point world)
    {
        var comment = new BoardPinComment
        {
            Id = BoardOpFactory.NewId(),
            TargetItemId = HitItem(world)?.Id,
            X = world.X,
            Y = world.Y,
            Author = state.LocalNick,
            Text = "",
            CreatedAt = NowMs(),
        };
        state.ApplyOps([state.Session.Ops.UpsertComment(comment, BoardOpFactory.NewBatchId())]);
        state.SetTool(BoardTool.Select);
        state.SelectComment(comment.Id);
        state.RequestEditComment(comment.Id);
    }

    private bool HandleKey(Key key)
    {
        bool ctrl = Ctrl, shift = Shift;
        switch (key)
        {
            case Key.Space when Keyboard.Modifiers == ModifierKeys.None:
                if (!spaceHeld)
                {
                    spaceHeld = true;
                    UpdateCursor();
                }
                return true;
            case Key.Escape:
                return Escape();
            case Key.Delete or Key.Back when !ctrl:
                if (drag == DragMode.None) DeleteSelection();
                return true;
            case Key.Z when ctrl:
                if (drag != DragMode.None) return true;
                if (shift) state.Redo();
                else state.Undo();
                return true;
            case Key.Y when ctrl:
                if (drag == DragMode.None) state.Redo();
                return true;
            case Key.A when ctrl:
                state.SetSelection(liveItems.Select(i => i.Id), state.PrimarySelectedId);
                return true;
            case Key.V when ctrl && !shift:
                if (drag == DragMode.None) Paste(null);
                return true;
            case Key.D0 or Key.NumPad0 when !ctrl:
                FitToContent(false);
                return true;
            case Key.D1 or Key.NumPad1 when !ctrl:
                ZoomTo(1.0);
                return true;
            case Key.Left or Key.Right or Key.Up or Key.Down when !ctrl:
                return Nudge(key, shift ? 10 : 1);
            default:
                return false;
        }
    }

    /// Ends the last thing begun; false when there is nothing to end, and the key goes on to whoever shows the board.
    private bool Escape()
    {
        if (Connecting)
        {
            EndConnect();
            return true;
        }
        if (drag != DragMode.None)
        {
            drag = DragMode.None;
            if (IsMouseCaptured) ReleaseMouseCapture();
            ResetDrag();
            Invalidate();
            return true;
        }
        if (selectedMarkup is not null)
        {
            selectedMarkup = null;
            RequestOverlay();
            return true;
        }
        if (state.SelectedItemIds.Count > 0 || state.SelectedFrameId is not null || state.SelectedCommentId is not null)
        {
            state.ClearSelection();
            return true;
        }
        if (state.Tool == BoardTool.Select) return false;
        state.SetTool(BoardTool.Select);
        return true;
    }

    /// Arrow keys move the selected cards (and what is stuck to them) by one board unit, ten with Shift.
    private bool Nudge(Key key, double step)
    {
        if (drag != DragMode.None) return true;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (string id in state.SelectedItemIds)
            if (liveById.TryGetValue(id, out var item) && !item.Locked) ids.Add(id);
        if (ids.Count == 0) return false;
        var delta = key switch
        {
            Key.Left => new Vector(-step, 0),
            Key.Right => new Vector(step, 0),
            Key.Up => new Vector(0, -step),
            _ => new Vector(0, step),
        };
        string batch = BoardOpFactory.NewBatchId();
        var factory = state.Session.Ops;
        var ops = new List<BoardOp>();
        foreach (string id in ids)
        {
            var item = liveById[id];
            ops.Add(factory.SetField(id, "x", item.X + delta.X, batch));
            ops.Add(factory.SetField(id, "y", item.Y + delta.Y, batch));
        }
        AddAttachedMoves(ops, ids, delta, batch);
        state.ApplyOps(ops);
        return true;
    }

    /// 삭제 pressed outside the board's own menu.
    public void DeleteChosen() => DeleteSelection();

    /// Delete: the picked stroke or stamp, the selected comment, the selected frame (its cards stay, out of the frame),
    /// or the selected cards that are not pinned (with the links that ran to them).
    private void DeleteSelection()
    {
        string batch = BoardOpFactory.NewBatchId();
        var factory = state.Session.Ops;
        var ops = new List<BoardOp>();
        if (selectedMarkup is { } mark)
        {
            ops.Add(factory.Delete(mark.Kind, mark.Id, batch));
            selectedMarkup = null;
        }
        else if (state.SelectedCommentId is { } commentId)
            ops.Add(factory.Delete(BoardEntityKind.Comment, commentId, batch));
        else if (state.SelectedFrameId is { } frameId)
            ops.AddRange(BoardDeletes.Frame(state.Doc, factory, frameId, batch));
        else
            ops.AddRange(BoardDeletes.Cards(state.Doc, factory, state.SelectedItemIds, batch));
        if (ops.Count == 0) return;
        state.ApplyOps(ops);
        state.ClearSelection();
        RequestOverlay();
    }

    private void UpdateDrop(DragEventArgs e)
    {
        if (disposed) return;
        Point screen = e.GetPosition(this);
        string? target = null;
        string? hint = null;
        if (e.Data.GetDataPresent(BoardChatDragPayload.DragFormat) && e.Data.GetData(BoardChatDragPayload.DragFormat) is BoardChatDragPayload payload && payload.CanDropOn(state.BoardId))
        {
            // a live card of the chat lands where it is let go, over a card too: no card is lit for it
            bool live = payload.SurfaceId is not null;
            target = live ? null : HitItem(ScreenToWorld(screen))?.Id;
            hint = live ? DropLiveCardHint : target is null ? DropOnBoardHint : DropOnCardHint;
            e.Effects = DragDropEffects.Copy;
        }
        else if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            hint = DropFilesHint;
            e.Effects = DragDropEffects.Copy;
        }
        else e.Effects = DragDropEffects.None;
        e.Handled = true;
        if (target != dropTargetCardId)
        {
            dropTargetCardId = target;
            sceneDirty = true; // the card under the bubble is drawn lit
        }
        dropHint = hint;
        dropHintScreen = screen;
        RequestOverlay();
    }

    private void ClearDropHint()
    {
        if (dropHint is null && dropTargetCardId is null) return;
        if (dropTargetCardId is not null) sceneDirty = true;
        dropHint = null;
        dropTargetCardId = null;
        RequestOverlay();
    }

    /// Dropped files: pictures (PNG, JPEG, GIF, WebP up to 200 MB) become image cards kept in the board's assets; every
    /// other file a file pin, copied in up to 50 MB and linked where it is above. Read off the UI thread, one batch. Their
    /// cards are placed also when the board is no longer the one shown.
    private void ImportFiles(IReadOnlyList<string> paths, Point at)
    {
        string dir = state.BoardDir;
        var copied = new List<DroppedFile>(); // under its own lock: Bloom ending places what is there while the rest is copied
        TakeIn(Task.Run(() => ReadDroppedFiles(dir, paths, copied)), () => PlaceFiles(copied, at));
    }

    private void PlaceFiles(List<DroppedFile> copied, Point at)
    {
        List<DroppedFile> files;
        lock (copied) files = [.. copied];
        if (files.Count == 0) return;
        long now = NowMs();
        string batch = BoardOpFactory.NewBatchId();
        var factory = state.Session.Ops;
        var ops = new List<BoardOp>();
        var ids = new List<string>();
        double z = state.NextZ();
        string? frameId = FrameAt(at)?.Id;
        for (int i = 0; i < files.Count; i++)
        {
            var file = files[i];
            BoardItem item;
            if (file.Image is { } image)
            {
                item = BoardItem.Create(BoardItemKind.Image, now);
                item.Image = image;
                (item.W, item.H) = FitSize(image.OriginalWidth, image.OriginalHeight, 360);
            }
            else
            {
                item = BoardItem.Create(BoardItemKind.FilePin, now);
                item.FilePin = file.Pin;
                item.W = 260;
                item.H = 96;
            }
            item.X = at.X + (i * 28) - (item.W * 0.5);
            item.Y = at.Y + (i * 28) - (item.H * 0.5);
            item.Z = z + i;
            item.FrameId = frameId;
            ops.Add(factory.UpsertItem(item, batch));
            ids.Add(item.Id);
        }
        state.ApplyOps(ops);
        state.SetSelection(ids, ids[0]);
    }

    /// Each file goes into `copied` once it is in the board's assets.
    private static void ReadDroppedFiles(string boardDir, IReadOnlyList<string> paths, List<DroppedFile> copied)
    {
        foreach (string path in paths)
        {
            try
            {
                if (!File.Exists(path)) continue; // folders are left out
                var file = BoardPictureFile.CopyIn(boardDir, path) is { } image ? new DroppedFile(image, null) : new DroppedFile(null, BoardAssets.ImportFile(boardDir, path));
                lock (copied) copied.Add(file);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                Log.Error("board file drop " + Path.GetFileName(path), e);
            }
        }
    }

    /// The card size for a picture: its aspect, the longer side `max`; 320 × 240 when its size is unknown.
    private static (double W, double H) FitSize(int width, int height, double max)
    {
        if (width <= 0 || height <= 0) return (320, 240);
        double scale = max / Math.Max(width, height);
        return (Math.Max(MinCardSide, width * scale), Math.Max(MinCardSide, height * scale));
    }

    private void UpdateHover(Point screen, Point world)
    {
        if (state.Tool != BoardTool.Select || spaceHeld)
        {
            SetHover(null);
            return;
        }
        var hit = HitItem(world);
        SetHover(hit?.Id);
        Cursor? cursor = null;
        if (ResizeTarget() is { } sized && HitHandle(screen, sized) is int handle)
            cursor = handle is 0 or 4 ? Cursors.SizeNWSE : handle is 2 or 6 ? Cursors.SizeNESW : handle is 1 or 5 ? Cursors.SizeNS : Cursors.SizeWE;
        else if (hit is { Kind: BoardItemKind.Compare, Locked: false, Compare: { Mode: CompareMode.Split } split }
            && Math.Abs(world.X - (hit.X + (hit.W * split.SplitRatio))) * Viewport.Zoom <= DividerHit)
            cursor = Cursors.SizeWE;
        else if (SwatchAt(world) is not null) cursor = Cursors.Hand;
        if (Cursor != cursor) Cursor = cursor;
    }

    /// The colour under a picture that `world` is on (a press copies it), while the colours are large enough to be aimed at.
    private string? SwatchAt(Point world) =>
        Viewport.Zoom >= SwatchLeastZoom && HitItem(world) is { Kind: BoardItemKind.Image } card ? BoardImageStrip.HexAt(card, state.Doc, world) : null;

    private void SetHover(string? id)
    {
        if (id == hoveredItemId) return;
        hoveredItemId = id;
        sceneDirty = true;
        QueueRender();
    }

    private void UpdateCursor()
    {
        Cursor? cursor = null;
        if (Connecting) cursor = Cursors.Cross;
        else if (drag == DragMode.Pan) cursor = Cursors.ScrollAll;
        else if (spaceHeld || state.Tool == BoardTool.Hand) cursor = Cursors.Hand;
        else if (state.Tool is BoardTool.Pen or BoardTool.Highlighter or BoardTool.Line or BoardTool.Arrow or BoardTool.Rect
                 or BoardTool.Ellipse or BoardTool.Frame or BoardTool.Laser or BoardTool.Eraser)
            cursor = Cursors.Cross;
        else if (state.Tool is BoardTool.Sticky or BoardTool.Stamp or BoardTool.PinComment or BoardTool.Markdown or BoardTool.Typo)
            cursor = Cursors.Pen;
        if (Cursor != cursor) Cursor = cursor;
        SyncUiInput(); // the live layer's input follows the same tool, Space and drag state as the cursor
    }

    /// The single selected card when it can be resized (not pinned, not turned).
    private BoardItem? ResizeTarget()
    {
        if (state.Tool != BoardTool.Select || state.SelectedItemIds.Count != 1 || state.PrimarySelectedId is not { } id) return null;
        return liveById.TryGetValue(id, out var item) && !item.Locked && item.Rotation % 360 == 0 ? item : null;
    }

    /// The handle under the pointer: 0 top-left, then clockwise to 7 left.
    private int? HitHandle(Point screen, BoardItem item)
    {
        Rect[] handles = HandleRects(Viewport.WorldToScreen(ItemBounds(item)));
        for (int i = 0; i < handles.Length; i++)
        {
            Rect r = handles[i];
            r.Inflate(HandleHit - (r.Width * 0.5), HandleHit - (r.Height * 0.5));
            if (r.Contains(screen)) return i;
        }
        return null;
    }

    /// On the edge of the card at `screen`.
    private static Rect[] HandleRects(Rect screen)
    {
        const double s = HandleSide;
        double l = screen.Left, t = screen.Top, r = screen.Right, b = screen.Bottom;
        double cx = l + (screen.Width * 0.5), cy = t + (screen.Height * 0.5);
        Rect At(double x, double y) => new(x - (s * 0.5), y - (s * 0.5), s, s);
        return [At(l, t), At(cx, t), At(r, t), At(r, cy), At(r, b), At(cx, b), At(l, b), At(l, cy)];
    }

    /// The topmost card under a board point (turned cards hit in their own frame).
    private BoardItem? HitItem(Point world)
    {
        for (int i = liveItems.Count - 1; i >= 0; i--)
            if (Contains(liveItems[i], world)) return liveItems[i];
        return null;
    }

    private static bool Contains(BoardItem item, Point world)
    {
        Rect r = ItemBounds(item);
        return r.Contains(Unturned(r, item.Rotation, world));
    }

    /// `at` as a card in `card` turned by `degrees` about its middle sees it: compared with the card as if it stood straight.
    internal static Point Unturned(Rect card, double degrees, Point at)
    {
        if (degrees % 360 == 0) return at;
        double a = -degrees * Math.PI / 180;
        double cx = card.X + (card.Width * 0.5), cy = card.Y + (card.Height * 0.5);
        double dx = at.X - cx, dy = at.Y - cy;
        return new Point(cx + (dx * Math.Cos(a)) - (dy * Math.Sin(a)), cy + (dx * Math.Sin(a)) + (dy * Math.Cos(a)));
    }

    /// The topmost frame a board point falls in.
    private BoardFrame? FrameAt(Point world)
    {
        var frames = state.Doc.Frames;
        for (int i = frames.Count - 1; i >= 0; i--)
            if (FrameRect(frames[i]).Contains(world)) return frames[i];
        return null;
    }

    /// A frame's title strip (just above its top edge, or the top band inside it): where a frame is picked and dragged.
    private BoardFrame? HitFrameTitle(Point world)
    {
        var frames = state.Doc.Frames;
        double above = 28 / Viewport.Zoom;
        for (int i = frames.Count - 1; i >= 0; i--)
        {
            var f = frames[i];
            if (new Rect(f.X, f.Y - above, Math.Max(1, f.W), above + Math.Min(Math.Max(1, f.H), 36)).Contains(world)) return f;
        }
        return null;
    }

    private MarkupRef? HitMarkup(Point world)
    {
        var doc = state.Doc;
        for (int i = doc.Stamps.Count - 1; i >= 0; i--)
            if (BoardMarkupPainter.HitsStamp(doc.Stamps[i], world)) return new MarkupRef(BoardEntityKind.Stamp, doc.Stamps[i].Id);
        double tolerance = StrokeHit / Viewport.Zoom;
        for (int i = doc.Strokes.Count - 1; i >= 0; i--)
        {
            var stroke = doc.Strokes[i];
            if (StrokeDistance(stroke, world) <= tolerance + (stroke.Width * 0.5)) return new MarkupRef(BoardEntityKind.Stroke, stroke.Id);
        }
        return null;
    }

    private Rect? MarkupBounds(MarkupRef mark)
    {
        var doc = state.Doc;
        if (mark.Kind == BoardEntityKind.Stamp)
            return doc.Stamps.Find(s => s.Id == mark.Id) is { } stamp ? BoardMarkupPainter.StampOutline(stamp) : null;
        if (doc.Strokes.Find(s => s.Id == mark.Id) is not { } stroke) return null;
        Rect r = StrokeBounds(stroke);
        return r.IsEmpty ? null : r;
    }

    /// Board distance from a point to what a stroke draws: its outline for rectangles and ellipses, its polyline otherwise.
    private static double StrokeDistance(BoardStroke stroke, Point p)
    {
        var pts = stroke.Points;
        if (pts.Count == 0) return double.MaxValue;
        if (pts.Count == 1) return (p - new Point(pts[0].X, pts[0].Y)).Length;
        if (stroke.Tool is StrokeTool.Rect or StrokeTool.Ellipse)
        {
            var a = pts[0];
            var b = pts[^1];
            double l = Math.Min(a.X, b.X), r = Math.Max(a.X, b.X), t = Math.Min(a.Y, b.Y), btm = Math.Max(a.Y, b.Y);
            if (stroke.Tool == StrokeTool.Rect)
            {
                var tl = new Point(l, t);
                var tr = new Point(r, t);
                var br = new Point(r, btm);
                var bl = new Point(l, btm);
                return Math.Min(Math.Min(Segment(p, tl, tr), Segment(p, tr, br)), Math.Min(Segment(p, br, bl), Segment(p, bl, tl)));
            }
            double rx = Math.Max(0.5, (r - l) * 0.5), ry = Math.Max(0.5, (btm - t) * 0.5);
            double nx = (p.X - (l + rx)) / rx, ny = (p.Y - (t + ry)) / ry;
            return Math.Abs(Math.Sqrt((nx * nx) + (ny * ny)) - 1) * Math.Min(rx, ry);
        }
        double best = double.MaxValue;
        for (int i = 1; i < pts.Count; i++)
            best = Math.Min(best, Segment(p, new Point(pts[i - 1].X, pts[i - 1].Y), new Point(pts[i].X, pts[i].Y)));
        return best;
    }

    private static double Segment(Point p, Point a, Point b)
    {
        Vector ab = b - a;
        double len2 = ab.LengthSquared;
        if (len2 <= 0) return (p - a).Length;
        double t = Math.Clamp(Vector.Multiply(p - a, ab) / len2, 0, 1);
        return (p - (a + (ab * t))).Length;
    }

    /// While a drag moves or reshapes a card, it (and what hangs on it) is drawn in the overlay instead of its layer.
    private bool IsInDrag(string? itemId) =>
        itemId is not null && (movingIds.Contains(itemId) || (ghost is not null && ghost.Id == itemId));

    /// A stroke or stamp picked with the Select tool (kept here: the shared selection holds cards, a frame or a comment).
    private sealed record MarkupRef(BoardEntityKind Kind, string Id);

    private sealed record DroppedFile(BoardImage? Image, BoardFilePin? Pin);
}
