using System;
using System.Windows;
using System.Windows.Threading;

namespace Bloom.Ui.Board;

/// The work card over the board, beside the selected cards: to their right, or to their left when the right has no
/// room (below or above them when neither side has room), never over the bottom row. It follows the view as it pans and
/// keeps out of the way while something on the board is dragged or the zoom changes, back once things are still for
/// SettleMs. It is gone while nothing is selected, a card's words are written in place, or the selection is out of
/// sight; and one picture alone has its line (BoardImageLine) instead, until that line's 더보기 asks for the card.
internal sealed class BoardWorkCardFloat : SmoothBorder, IDisposable
{
    /// How long the zoom must stay put before the card comes back.
    private const int SettleMs = 220;

    private readonly BoardUiState state;
    private readonly WpfBoardSurface surface;
    private readonly BoardInlineEditor editor;
    private readonly BoardWorkCardView view;
    private readonly DispatcherTimer settle = new() { Interval = TimeSpan.FromMilliseconds(SettleMs) };
    private double lastZoom;
    private bool settling, repaintQueued, disposed;

    public BoardWorkCardFloat(BoardUiState state, WpfBoardSurface surface, BoardInlineEditor editor)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(surface);
        ArgumentNullException.ThrowIfNull(editor);
        this.state = state;
        this.surface = surface;
        this.editor = editor;
        lastZoom = state.Viewport.Zoom;

        Width = BoardPanelKit.PanelWidth;
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        BorderThickness = new Thickness(1);
        Role = () => Radii.Menu;
        Visibility = Visibility.Collapsed;
        view = new BoardWorkCardView(state, surface.Pictures);
        Child = view;

        settle.Tick += OnSettled;
        state.SelectionChanged += Place;
        state.SnapshotChanged += Place;
        state.UiModeChanged += Place;
        state.WorkCardAskedChanged += Place;
        state.ViewportChanged += OnViewportChanged;
        surface.DragChanged += Place;
        surface.SizeChanged += OnSurfaceSized;
        editor.IsVisibleChanged += OnEditorShown;
        SizeChanged += OnSized;
        Restyle();
    }

    /// The card's contents (tests, QA).
    internal BoardWorkCardView View => view;

    public override void Restyle()
    {
        base.Restyle();
        BoardPanelKit.PaintFloating(this);
        // the window's own restyle and a style switch walking the window arrive together: the card is built again once
        if (disposed || repaintQueued) return;
        repaintQueued = true;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            repaintQueued = false;
            if (!disposed) view.Repaint();
        }), DispatcherPriority.Render);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        settle.Stop();
        settle.Tick -= OnSettled;
        state.SelectionChanged -= Place;
        state.SnapshotChanged -= Place;
        state.UiModeChanged -= Place;
        state.WorkCardAskedChanged -= Place;
        state.ViewportChanged -= OnViewportChanged;
        surface.DragChanged -= Place;
        surface.SizeChanged -= OnSurfaceSized;
        editor.IsVisibleChanged -= OnEditorShown;
        SizeChanged -= OnSized;
        view.Dispose();
    }

    private void OnViewportChanged()
    {
        double zoom = state.Viewport.Zoom;
        if (Math.Abs(zoom - lastZoom) > 1e-9)
        {
            lastZoom = zoom;
            settling = true;
            settle.Stop();
            settle.Start();
        }
        Place();
    }

    private void OnSettled(object? sender, EventArgs e)
    {
        settle.Stop();
        settling = false;
        Place();
    }

    private void OnSurfaceSized(object sender, SizeChangedEventArgs e) => Place();

    private void OnEditorShown(object sender, DependencyPropertyChangedEventArgs e) => Place();

    private void OnSized(object sender, SizeChangedEventArgs e)
    {
        if (e.HeightChanged) Place();
    }

    /// Shown or not, and where: worked out again whenever the selection, the board, the view or the room changes.
    public void Place()
    {
        if (disposed) return;
        bool wanted = state.ViewMode == BoardViewMode.Board && !editor.IsEditing && (state.LonePicture is null || state.WorkCardAsked);
        Rect? selection = wanted ? SelectionOnScreen() : null;
        if (selection is not { } sel)
        {
            Visibility = Visibility.Collapsed;
            view.SetActive(false);
            return;
        }
        view.SetActive(true);
        var stage = new Rect(0, 0, surface.ActualWidth, surface.ActualHeight);
        if (surface.Dragging || settling || stage.Width < 1 || !stage.IntersectsWith(sel))
        {
            Visibility = Visibility.Hidden;
            return;
        }

        double gap = BoardPanelKit.Gap;
        MaxHeight = Math.Max(120, stage.Height - gap - BoardToolRow.BottomReserve);
        double h = ActualHeight;
        if (Visibility != Visibility.Visible || h < 1)
        {
            Measure(new Size(Width, MaxHeight));
            h = DesiredSize.Height;
        }
        Margin = Where(sel, stage, Width, h);
        Visibility = Visibility.Visible;
    }

    /// The selected cards' bounds in the surface's coordinates; null when no card is selected.
    private Rect? SelectionOnScreen()
    {
        Rect bounds = Rect.Empty;
        foreach (string id in state.SelectedItemIds)
            if (state.FindLiveItem(id) is { } item) bounds.Union(new Rect(item.X, item.Y, Math.Max(1, item.W), Math.Max(1, item.H)));
        return bounds.IsEmpty ? null : state.Viewport.WorldToScreen(bounds);
    }

    /// The card's place for a selection at `sel` (screen) on a board of `stage`: beside the selection (right, else left)
    /// with its top at the selection's; when neither side has room, below it, else above it; else as near as the room
    /// allows. Always between the board's top and the bottom row.
    internal static Thickness Where(Rect sel, Rect stage, double w, double h)
    {
        double gap = BoardPanelKit.Gap;
        double right = stage.Width - gap;
        double bottom = stage.Height - BoardToolRow.BottomReserve;
        double top = Math.Clamp(sel.Top, gap, Math.Max(gap, bottom - h));
        if (sel.Right + gap + w <= right) return At(sel.Right + gap, top);
        if (sel.Left - gap - w >= gap) return At(sel.Left - gap - w, top);
        double x = Math.Clamp(sel.Left, gap, Math.Max(gap, right - w));
        if (sel.Bottom + gap + h <= bottom) return At(x, sel.Bottom + gap);
        if (sel.Top - gap - h >= gap) return At(x, sel.Top - gap - h);
        return At(x, top);
    }

    private static Thickness At(double x, double y) => new(Math.Round(x), Math.Round(y), 0, 0);
}
