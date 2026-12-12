using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Bloom.Ui.Board;

/// Live card bodies on the canvas: one hosted FrameworkElement per card id, inside WpfBoardSurface between the card layer
/// and the link layer, so links, markup and the overlay (selection, peers' cursors, the laser) are drawn over them. The
/// layer holds board (world) coordinates and the surface moves it with the same transform as its board layers, so a pan
/// or zoom needs no layout. Each content sits at its card's body (below the header), turned with the card and clipped
/// to the card's shape minus the cards above it (WPF hit testing honours the clip, so covered parts take no clicks).
/// The surface decides where each card is and which are live (BoardUiLivePolicy); a card that is not live is hidden
/// here and drawn by the surface as the picture its owner supplies (IBoardUiPicture). Belongs to the board window: the
/// surface clears it when it is disposed.
internal sealed class BoardUiLayer : Panel
{
    /// A content height that moves less than this (board units) is not reported again.
    private const double HeightEpsilon = 0.5;

    /// The longest side of a picture made by Snapshot, in pixels.
    private const int MaxSnapshotPixels = 4096;

    private readonly Dictionary<string, Slot> slots = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> pendingHeights = new(StringComparer.Ordinal);
    private HashSet<string> live = new(StringComparer.Ordinal);
    private bool heightsQueued;

    public BoardUiLayer()
    {
        // world units under a scale: rounding to device pixels here would round board units
        UseLayoutRounding = false;
        SnapsToDevicePixels = false;
        ClipToBounds = false;
    }

    /// A hosted content's height laid out at its card's width changed (card id, height in board units, the body only:
    /// the card is this plus the header).
    public event Action<string, double>? ContentHeightChanged;

    /// A content was hosted or removed or its picture dropped: the surface lays the layer out and draws again.
    public event Action? Changed;

    public int Count => slots.Count;

    public IReadOnlyCollection<string> HostedIds => slots.Keys;

    /// The cards whose content is live controls now (the rest are pictures).
    public IReadOnlySet<string> LiveIds => live;

    /// Puts `content` in the body of card `itemId` (replacing what was there); `picture` is what the body is drawn as
    /// when it is not live (none: the painter's own body shows).
    public void Host(string itemId, FrameworkElement content, IBoardUiPicture? picture = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(itemId);
        ArgumentNullException.ThrowIfNull(content);
        RemoveSlot(itemId);
        var slot = new Slot(itemId, picture) { Child = content, Visibility = Visibility.Collapsed };
        slots[itemId] = slot;
        Children.Add(slot);
        Changed?.Invoke();
    }

    public bool Remove(string itemId)
    {
        if (!RemoveSlot(itemId)) return false;
        Changed?.Invoke();
        return true;
    }

    public bool IsHosted(string itemId) => slots.ContainsKey(itemId);

    public bool IsLive(string itemId) => live.Contains(itemId);

    public FrameworkElement? ContentOf(string itemId) => slots.TryGetValue(itemId, out var slot) ? slot.Child as FrameworkElement : null;

    /// The content's height at its card's width from the last layout (board units, body only); null before the card has
    /// been placed on the board once.
    public double? ContentHeight(string itemId) =>
        slots.TryGetValue(itemId, out var slot) && slot.ReportedHeight >= 0 ? slot.ReportedHeight : null;

    /// The card whose content holds the keyboard focus, if any.
    public string? FocusedItemId()
    {
        if (!IsKeyboardFocusWithin) return null;
        foreach (var (id, slot) in slots)
            if (slot.IsKeyboardFocusWithin) return id;
        return null;
    }

    /// The content of `itemId` looks different now: its kept picture is made again the next time it is drawn.
    public void InvalidatePicture(string itemId)
    {
        if (!slots.TryGetValue(itemId, out var slot) || slot.Picture is null) return;
        slot.Picture = null;
        Changed?.Invoke();
    }

    /// The body picture of `itemId` at `size` (board units) and `scale` (pixels per unit), kept until the size, the scale
    /// or the content changes. `anySize`: a kept picture of another size will do (a resize ghost, drawn every move).
    public ImageSource? PictureFor(string itemId, Size size, double scale, bool anySize)
    {
        if (!slots.TryGetValue(itemId, out var slot) || slot.Source is null || size.Width < 1 || size.Height < 1 || scale <= 0) return null;
        if (slot.Picture is { } kept && slot.PictureScale == scale && (anySize || SameSize(slot.PictureSize, size))) return kept;
        slot.Picture = slot.Source.Render(size, scale);
        slot.PictureSize = size;
        slot.PictureScale = scale;
        return slot.Picture;
    }

    /// `element` (not in any tree) laid out at `size`'s width, cut at its height, drawn at `scale` pixels per unit. A helper
    /// for IBoardUiPicture implementations that draw a second copy of their content off the screen.
    public static ImageSource Snapshot(FrameworkElement element, Size size, double scale)
    {
        ArgumentNullException.ThrowIfNull(element);
        double k = Math.Min(scale, MaxSnapshotPixels / Math.Max(1, Math.Max(size.Width, size.Height)));
        element.Measure(new Size(size.Width, double.PositiveInfinity));
        element.Arrange(new Rect(size));
        element.UpdateLayout();
        int w = (int)Math.Clamp(Math.Ceiling(size.Width * k), 1, MaxSnapshotPixels);
        int h = (int)Math.Clamp(Math.Ceiling(size.Height * k), 1, MaxSnapshotPixels);
        // the bitmap's edge cuts what runs past `size`
        var bitmap = new RenderTargetBitmap(w, h, 96 * k, 96 * k, PixelFormats.Pbgra32);
        bitmap.Render(element);
        bitmap.Freeze();
        return bitmap;
    }

    /// Where card `itemId`'s body is on the board, its turn (degrees, about `pivot` in the body's own coordinates) and
    /// the part of it that shows and takes input (`clip`, in the body's coordinates, frozen).
    internal void Place(string itemId, Rect body, double rotation, Point pivot, Geometry clip)
    {
        if (!slots.TryGetValue(itemId, out var slot)) return;
        bool wasPlaced = slot.Placed;
        if (!wasPlaced || slot.Body.Size != body.Size) InvalidateMeasure();
        if (!wasPlaced || slot.Body.Location != body.Location) InvalidateArrange();
        slot.Placed = true;
        slot.Body = body;
        if (slot.Rotation != rotation || slot.Pivot != pivot)
        {
            slot.Rotation = rotation;
            slot.Pivot = pivot;
            slot.RenderTransform = rotation % 360 == 0 ? Transform.Identity : Frozen(new RotateTransform(rotation, pivot.X, pivot.Y));
        }
        slot.Clip = clip;
        SyncVisibility(slot);
    }

    /// Card `itemId` is not on the board (deleted, or not arrived yet): its content stays hosted but out of layout.
    internal void Unplace(string itemId)
    {
        if (!slots.TryGetValue(itemId, out var slot) || !slot.Placed) return;
        slot.Placed = false;
        SyncVisibility(slot);
    }

    /// The live set from BoardUiLivePolicy; true when it changed (the surface draws the pictures again).
    internal bool SetLive(HashSet<string> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (live.SetEquals(ids)) return false;
        live = ids;
        foreach (var slot in slots.Values) SyncVisibility(slot);
        return true;
    }

    internal void Clear()
    {
        foreach (var slot in slots.Values) slot.Child = null;
        slots.Clear();
        pendingHeights.Clear();
        live = new HashSet<string>(StringComparer.Ordinal);
        Children.Clear();
        ContentHeightChanged = null;
        Changed = null;
    }

    /// Each placed content is measured at its card's width with no height limit: that height is what it wants.
    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var slot in slots.Values)
        {
            if (!slot.Placed) continue;
            slot.Measure(new Size(slot.Body.Width, double.PositiveInfinity));
            double height = slot.DesiredSize.Height;
            if (Math.Abs(height - slot.ReportedHeight) <= HeightEpsilon) continue;
            slot.ReportedHeight = height;
            pendingHeights[slot.Id] = height;
        }
        if (pendingHeights.Count > 0 && !heightsQueued)
        {
            heightsQueued = true;
            // told after layout: a listener that writes the card's height must not run inside a measure pass
            _ = Dispatcher.BeginInvoke(RaiseHeights, DispatcherPriority.Loaded);
        }
        return default;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (var slot in slots.Values)
            if (slot.Placed) slot.Arrange(slot.Body);
        return finalSize;
    }

    private void RaiseHeights()
    {
        heightsQueued = false;
        if (pendingHeights.Count == 0) return;
        var told = new List<KeyValuePair<string, double>>(pendingHeights);
        pendingHeights.Clear();
        foreach (var (id, height) in told)
            if (slots.ContainsKey(id)) ContentHeightChanged?.Invoke(id, height);
    }

    private bool RemoveSlot(string itemId)
    {
        if (!slots.Remove(itemId, out var slot)) return false;
        live.Remove(itemId);
        pendingHeights.Remove(itemId);
        Children.Remove(slot);
        slot.Child = null;
        return true;
    }

    /// Placed and live: shown. Placed and not live: hidden, still laid out (its height stays known). Not placed: out.
    private void SyncVisibility(Slot slot)
    {
        var visibility = !slot.Placed ? Visibility.Collapsed : live.Contains(slot.Id) ? Visibility.Visible : Visibility.Hidden;
        if (slot.Visibility != visibility) slot.Visibility = visibility;
    }

    private static bool SameSize(Size a, Size b) => Math.Abs(a.Width - b.Width) < 0.5 && Math.Abs(a.Height - b.Height) < 0.5;

    private static RotateTransform Frozen(RotateTransform transform)
    {
        transform.Freeze();
        return transform;
    }

    /// One card's content with where it goes; its own RenderTransform and Clip are the layer's, the content's stay its own.
    private sealed class Slot(string id, IBoardUiPicture? source) : Decorator
    {
        public string Id { get; } = id;

        public IBoardUiPicture? Source { get; } = source;

        public bool Placed { get; set; }

        public Rect Body { get; set; } = Rect.Empty;

        public double Rotation { get; set; }

        public Point Pivot { get; set; }

        public double ReportedHeight { get; set; } = -1;

        public ImageSource? Picture { get; set; }

        public Size PictureSize { get; set; }

        public double PictureScale { get; set; }
    }
}
