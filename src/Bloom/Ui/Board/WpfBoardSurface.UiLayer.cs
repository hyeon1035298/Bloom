using System;
using System.Collections;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Board.Core;

namespace Bloom.Ui.Board;

/// The live card layer (BoardUiLayer) inside the surface: a visual and logical child between the card layer and the link
/// layer, laid out by the surface and moved by the same world transform as the board layers. Here: where each hosted
/// card's body is and what covers it, which cards are live (BoardUiLivePolicy), when the layer takes input, the keys and
/// the wheel while a live card has focus, and the picture drawn for a hosted card that is not live.
internal sealed partial class WpfBoardSurface
{
    /// Picture scales are powers of two in this range (pixels per board unit), so a zoom drift does not redraw them.
    private const double UiPictureScaleMin = 0.25, UiPictureScaleMax = 4;

    private readonly BoardUiLayer uiLayer = new();

    /// What each hosted card was last placed with (body, turn, the cards over it): unchanged places keep their clip.
    private readonly Dictionary<string, double[]> uiPlaces = new(StringComparer.Ordinal);

    /// The live card bodies over the card layer; whoever owns a card's content hosts it here.
    public BoardUiLayer UiLayer => uiLayer;

    /// A key or mouse event came from a live card's controls (in the layer or in chat): the board's one-key shortcuts,
    /// Delete and Ctrl+Z leave such keys to them.
    public bool IsFromLiveCard(object? source) => InUiLayer(source as DependencyObject);

    protected override IEnumerator LogicalChildren
    {
        get
        {
            if (disposed) yield break;
            yield return uiLayer;
            yield return draftLayer;
        }
    }

    /// The layers are measured and arranged at the surface's size; their children sit at board coordinates inside them.
    protected override Size MeasureOverride(Size availableSize)
    {
        uiLayer.Measure(availableSize);
        draftLayer.Measure(availableSize);
        return default;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        uiLayer.Arrange(new Rect(finalSize));
        draftLayer.Arrange(new Rect(finalSize));
        return finalSize;
    }

    /// The wheel over a live card zooms the board too: taken before a control (a text box's scroller) can use it.
    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        base.OnPreviewMouseWheel(e);
        if (disposed || e.Handled || !InUiLayer(e.OriginalSource as DependencyObject)) return;
        WheelBoard(e);
    }

    private void InitUiLayer()
    {
        AddLogicalChild(uiLayer);
        uiLayer.Changed += OnUiLayerChanged;
    }

    private void DisposeUiLayer()
    {
        uiLayer.Changed -= OnUiLayerChanged;
        uiLayer.Clear();
        uiPlaces.Clear();
        RemoveLogicalChild(uiLayer);
    }

    private void OnUiLayerChanged()
    {
        uiPlaces.Clear();
        InvalidateMeasure();
        Invalidate();
    }

    /// The layer takes input only with the Select tool, Space not held and no drag under way: the pen and the other tools
    /// draw over live cards as over any card, and a drag is never caught by a control it passes.
    private void SyncUiInput()
    {
        bool input = state.Tool == BoardTool.Select && !spaceHeld && drag == DragMode.None;
        if (uiLayer.IsHitTestVisible != input) uiLayer.IsHitTestVisible = input;
        if (state.Tool != BoardTool.Select && uiLayer.IsKeyboardFocusWithin) Focus();
    }

    /// A key typed in a live card's controls is theirs (the surface's shortcuts, Delete and Ctrl+Z are skipped); Esc gives
    /// the focus back to the board.
    private bool LeaveKeyToLiveCard(KeyEventArgs e, Key key)
    {
        if (!InUiLayer(e.OriginalSource as DependencyObject)) return false;
        if (key == Key.Escape) Focus();
        return true;
    }

    /// Before the board layers are drawn: the hosted cards' places when the scene changed, then the live set for this
    /// view. A change in the live set draws the cards again (their pictures come or go).
    private void SyncUiLayer(bool placesChanged)
    {
        if (uiLayer.Count == 0) return;
        if (placesChanged) PlaceUiContents();
        var hosted = new List<(string Id, Rect Bounds)>(uiLayer.Count);
        foreach (string id in uiLayer.HostedIds)
            if (liveById.TryGetValue(id, out var item)) hosted.Add((id, ItemCullBounds(item)));
        var live = BoardUiLivePolicy.Pick(hosted, VisibleWorldBounds, Viewport.Zoom, UiExcluded());
        if (uiLayer.FocusedItemId() is { } focused && !live.Contains(focused)) Focus();
        if (uiLayer.SetLive(live)) sceneDirty = true;
    }

    /// The cards a drag moves or reshapes: drawn in the overlay as pictures while it lasts.
    private IReadOnlySet<string> UiExcluded()
    {
        if (ghost is null) return movingIds;
        return new HashSet<string>(movingIds, StringComparer.Ordinal) { ghost.Id };
    }

    private void PlaceUiContents()
    {
        var placed = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < liveItems.Count; i++)
        {
            var item = liveItems[i];
            if (!uiLayer.IsHosted(item.Id)) continue;
            placed.Add(item.Id);
            PlaceUi(item, i);
        }
        foreach (string id in uiLayer.HostedIds)
        {
            if (placed.Contains(id)) continue;
            uiLayer.Unplace(id);
            uiPlaces.Remove(id);
        }
    }

    /// One hosted card: its body below the header, turned about the card's middle, cut to the card's rounded shape minus
    /// every card above it in Z that is not being dragged, each in its own shape and with the marks across its edge.
    private void PlaceUi(BoardItem item, int index)
    {
        var doc = state.Doc;
        Rect card = BoardCardFace.Card(item), body = BoardCardFace.Body(item, doc);
        double header = body.Y - card.Y;
        var key = new List<double> { body.X, body.Y, body.Width, body.Height, item.Rotation };
        var covers = new List<(BoardItem Item, CornerRadius Corners, Rect? Marks)>();
        Rect reach = ItemCullBounds(item);
        for (int j = index + 1; j < liveItems.Count; j++)
        {
            var other = liveItems[j];
            if (IsInDrag(other.Id) || !reach.IntersectsWith(ItemCullBounds(other))) continue;
            var corners = BoardCardFace.Corners(other, doc);
            var marks = BoardEdgeMarks.Bounds(other, doc);
            covers.Add((other, corners, marks));
            key.AddRange([other.X, other.Y, other.W, other.H, other.Rotation, corners.TopLeft, marks?.Width ?? 0]);
        }
        double[] place = [.. key];
        if (uiPlaces.TryGetValue(item.Id, out var last) && last.AsSpan().SequenceEqual(place)) return;
        uiPlaces[item.Id] = place;

        // the body's own coordinates: the card's turn undone about its middle, then the body's corner at the origin
        var middle = new Point(card.X + (card.Width * 0.5), card.Y + (card.Height * 0.5));
        var toBody = Matrix.Identity;
        toBody.RotateAt(-item.Rotation, middle.X, middle.Y);
        toBody.Translate(-body.X, -body.Y);
        Geometry clip = Geometry.Combine(
            BoardCardFace.Shape(new Rect(0, -header, card.Width, card.Height), BoardCardFace.Corners(item, doc)),
            new RectangleGeometry(new Rect(body.Size)),
            GeometryCombineMode.Intersect,
            null);
        foreach (var (other, corners, marks) in covers)
        {
            Rect r = BoardCardFace.Card(other);
            var m = Matrix.Identity;
            m.RotateAt(other.Rotation, r.X + (r.Width * 0.5), r.Y + (r.Height * 0.5));
            m.Append(toBody);
            var there = new MatrixTransform(m);
            var shape = BoardCardFace.Shape(r, corners).Clone();
            shape.Transform = there;
            clip = Geometry.Combine(clip, shape, GeometryCombineMode.Exclude, null);
            if (marks is { } edge)
                clip = Geometry.Combine(clip, new RectangleGeometry(edge, BoardPaintKit.PillRadius, BoardPaintKit.PillRadius) { Transform = there }, GeometryCombineMode.Exclude, null);
        }
        clip.Freeze();
        uiLayer.Place(item.Id, body, item.Rotation, new Point(middle.X - body.X, middle.Y - body.Y), clip);
    }

    /// A hosted card's body drawn as its picture: always in an export, in the view when it is not live (and for a drag's
    /// ghost). `pixelsPerUnit` picks the picture's scale; `px` is one device pixel in board units (the card's edge is
    /// left showing).
    private void DrawUiPicture(DrawingContext dc, BoardItem item, double pixelsPerUnit, double px, bool always)
    {
        if (uiLayer.Count == 0 || !uiLayer.IsHosted(item.Id)) return;
        bool reshaped = ReferenceEquals(item, ghost);
        if (!always && !reshaped && uiLayer.IsLive(item.Id)) return;
        Rect card = BoardCardFace.Card(item), body = BoardCardFace.Body(item, state.Doc);
        if (body.Height < 1) return;
        if (uiLayer.PictureFor(item.Id, body.Size, PictureScale(pixelsPerUnit), anySize: reshaped) is not { } picture) return;
        bool rotated = item.Rotation % 360 != 0;
        if (rotated) dc.PushTransform(new RotateTransform(item.Rotation, card.X + (card.Width * 0.5), card.Y + (card.Height * 0.5)));
        dc.PushClip(new RectangleGeometry(Rect.Inflate(card, -px, -px), BoardCardFace.Radius, BoardCardFace.Radius));
        dc.PushClip(new RectangleGeometry(body));
        dc.DrawImage(picture, new Rect(body.X, body.Y, picture.Width, picture.Height));
        dc.Pop();
        dc.Pop();
        if (rotated) dc.Pop();
    }

    private static double PictureScale(double pixelsPerUnit) =>
        Math.Pow(2, Math.Ceiling(Math.Log2(Math.Clamp(pixelsPerUnit, UiPictureScaleMin, UiPictureScaleMax))));

    private bool InUiLayer(DependencyObject? node)
    {
        while (node is not null)
        {
            if (node is LiveCardView || ReferenceEquals(node, uiLayer)) return true;
            if (ReferenceEquals(node, this)) return false;
            node = node is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
        }
        return false;
    }
}
