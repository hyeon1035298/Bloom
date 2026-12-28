using System;
using System.Windows;
using System.Windows.Threading;

namespace Bloom.Ui.Board;

/// Where the view stands: fitted to the whole board (맞춤), and what is held still while the board's room changes (the
/// chat column opening, the left side folding, the window made narrower).
internal sealed partial class WpfBoardSurface
{
    /// What stays free between a fitted board and the view's edges.
    private const double FitRoom = 24;

    /// How far inside the view's edges the cards kept in sight stay.
    private const double KeepRoom = 12;

    private double fittedZoom = double.NaN, fittedPanX, fittedPanY;
    private double leftEdgeMoved;

    /// What lies over the view's left edge (the folded side's tab) takes this much of it.
    public double LeftReserve { get; set; }

    /// The part of the view nothing floats over: clear of the bottom row and of the left edge's tab, a little in from the
    /// edges.
    private Rect FreeArea(Size view)
    {
        double width = Math.Max(1, view.Width - LeftReserve - (FitRoom * 2));
        double height = Math.Max(1, view.Height - FitRoom - BoardToolRow.BottomReserve);
        return new Rect(LeftReserve + ((view.Width - LeftReserve - width) / 2), Math.Min(FitRoom, view.Height / 2), width, height);
    }

    public void FitToContent() => FitToContent(Motion.ByPointer);

    internal void FitToContent(bool animate)
    {
        if (RenderSize.Width <= 1 || RenderSize.Height <= 1)
        {
            travel.Stop();
            fitPending = true;
            return;
        }
        fitPending = false;
        var target = new BoardViewport();
        target.FitRect(BoardUiState.ComputeContentBounds(state.Doc), FreeArea(RenderSize));
        fittedZoom = target.Zoom;
        fittedPanX = target.PanX;
        fittedPanY = target.PanY;
        travel.To(fittedPanX, fittedPanY, fittedZoom, animate);
    }

    /// The view has not been moved since it was fitted.
    private bool StandsFitted => Viewport.Zoom == fittedZoom && Viewport.PanX == fittedPanX && Viewport.PanY == fittedPanY;

    /// The view's left edge is about to move `dx` across the window: what is seen stays where it is on the screen. It is
    /// taken up with the change of size that comes along, or by itself when the width happens to stay the same.
    public void LeftEdgeMoves(double dx)
    {
        leftEdgeMoved += dx;
        if (disposed || leftEdgeMoved == 0) return;
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (disposed || leftEdgeMoved == 0) return;
            KeepView(RenderSize);
            leftEdgeMoved = 0;
        });
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        groundDirty = true;
        state.ViewSize = RenderSize;
        if (fitPending) FitToContent(false);
        else if (focusPending is { } pending)
        {
            focusPending = null;
            AnimateTo(pending);
        }
        else KeepView(e.PreviousSize);
        leftEdgeMoved = 0;
        // in the frame that shows the new size, so the board is never seen where it no longer is
        SyncViewport();
        RenderGround();
        Invalidate();
    }

    /// A fitted board is fitted again. Otherwise the zoom stays and the view moves only as far as it must for the
    /// selected cards, or the middle of what was seen, to stay in sight.
    private void KeepView(Size before)
    {
        if (before.Width <= 1 || before.Height <= 1 || travel.Running) return;
        if (StandsFitted)
        {
            FitToContent(false);
            return;
        }
        Rect held = HeldOnScreen(before);
        held.Offset(-leftEdgeMoved, 0);
        Vector shift = ShiftToKeep(held, before, RenderSize);
        shift.X -= leftEdgeMoved;
        if (shift is { X: 0, Y: 0 }) return;
        Viewport.PanX += shift.X;
        Viewport.PanY += shift.Y;
        state.NotifyViewportChanged();
    }

    /// The part of the selected cards that is in sight in a view of `size`, else that view's middle.
    private Rect HeldOnScreen(Size size)
    {
        var view = new Rect(size);
        Rect cards = Rect.Empty;
        foreach (string id in state.SelectedItemIds)
            if (state.FindLiveItem(id) is { } item) cards.Union(ItemBounds(item));
        if (!cards.IsEmpty)
        {
            Rect seen = Viewport.WorldToScreen(cards);
            seen.Intersect(view);
            if (!seen.IsEmpty) return seen;
        }
        return new Rect(size.Width / 2, size.Height / 2, 0, 0);
    }

    /// The least move that keeps `held` in sight as a view of `before` becomes one of `after`; what is larger than the
    /// view keeps its start in it, and a direction that did not change does not move.
    internal static Vector ShiftToKeep(Rect held, Size before, Size after)
    {
        return new Vector(
            before.Width == after.Width ? 0 : Along(held.Left, held.Right, after.Width),
            before.Height == after.Height ? 0 : Along(held.Top, held.Bottom, after.Height));

        static double Along(double from, double to, double room)
        {
            double start = from < 0 ? KeepRoom : Math.Min(KeepRoom, from);
            double end = Math.Max(start, room - KeepRoom);
            return Math.Max(start - from, Math.Min(0, end - to));
        }
    }
}
