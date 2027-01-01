using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Core;

namespace Bloom.Ui;

internal sealed partial class Launcher
{
    private readonly MotionTrack revealRail = new();
    private readonly MatrixTransform pageFit = new();
    private readonly RectangleGeometry railClip = new(), homeClip = new();
    private double? railVisible;
    private bool makingRoom; // the window is being widened for the rail, which comes out once it is
    private Thickness barAtRest, footAtRest, layoutAtRest, headAtRest;
    private bool slidingHome;
    private readonly List<Action<double>> railMoves = [];
    private readonly Dictionary<FrameworkElement, MatrixTransform> railOffsets = [];
    private Action? refitRailBoxes;

    private Rect SeenInWorkspace(FrameworkElement part) =>
        part.TransformToAncestor(workspace).TransformBounds(new Rect(part.RenderSize));

    internal void RefreshHomeSidebar()
    {
        bool open = !Settings.Current.HomeSidebarHidden;
        bool change = workspaceKey is { Can: true } key && (key.Rail > 0) != open && IsShowing;
        // Back at a width with no room for the rail there is nothing it could slide out of.
        bool sized = change && MakeRoomForRail(open);
        bool slide = change && (open || !sized) && Motion.Moves && !showInsights && !Held && !actions.IsOpen;
        var before = slide && AtHome ? RailBoxes() : null;
        var offsets = slide && railOffsets.Count > 0 ? new Dictionary<FrameworkElement, MatrixTransform>(railOffsets) : null;
        var paper = slide ? SeenInWorkspace(workspacePage) : default;
        double field = slide && AtHome ? SeenInWorkspace(bar).Left : bar.Margin.Left;
        double heading = toolHead.Margin.Left;
        double from = railVisible ?? (open ? 0 : 1);
        if (change)
        {
            if (revealRail.Running) FinishRail();
            if (slide) railVisible = from;
        }
        SyncWorkspace();
        if (!change) return;

        // A normal window resize can wait for WireHomeRoom. Here that would show the old
        // columns in the new viewport for a frame, then pull the far edge back into place.
        SettleLauncherLayout();
        if (!slide || railHost.Width <= 0 || workspacePage.ActualWidth <= 0)
        {
            railVisible = null;
            return;
        }
        slidingHome = AtHome;
        layoutAtRest = layout.Margin;
        headAtRest = toolHead.Margin;
        barAtRest = bar.Margin;
        footAtRest = foot.Margin;
        var target = SeenInWorkspace(workspacePage);
        double fieldDelta = field - (slidingHome ? SeenInWorkspace(bar).Left : barAtRest.Left);
        double extra = Math.Max(0, target.Left - paper.Left);
        double progress = 0;
        if (slidingHome && homeGrid.IsVisible)
        {
            // The presenter clips at its own edge. Give it the union of the two viewports
            // once, without changing the body size the home was solved for.
            scroll.Margin = new Thickness(-extra, 0, 0, 0);
            homeGrid.RenderTransform = new TranslateTransform(extra, 0);
            scroll.Clip = homeClip;
            UpdateLayout();
            MoveRailBoxes(before!, offsets);
            // A live refresh can replace a block and rearrange its neighbours. Bind the
            // new controls to the same starting frame and clock before WPF paints them.
            refitRailBoxes = () =>
            {
                ClearRailMoves();
                UpdateLayout();
                if (!revealRail.Running) return;
                MoveRailBoxes(before!, offsets);
                foreach (var move in railMoves) move(progress);
            };
        }

        double to = open ? 1 : 0;
        double ms = open ? Motion.EnterMs : Motion.ExitMs;
        railHost.Clip = railClip;
        revealRail.Play(workspace, ms * Math.Sqrt(Math.Abs(to - from)), t =>
        {
            if (t >= 1) return; // FinishRail restores the layout and removes the clips.
            progress = ControlMotion.Fill(t);
            double visible = ControlMotion.Between(from, to, progress);
            railVisible = visible;
            double left = 1 - progress;
            double delta = (paper.Left - target.Left) * left;
            pageFit.Matrix = new Matrix(1 + (paper.Width / target.Width - 1) * left, 0, 0,
                1 + (paper.Height / target.Height - 1) * left, delta, (paper.Top - target.Top) * left);
            SlideBands(delta, fieldDelta * left, (heading - headAtRest.Left) * left);
            if (slidingHome)
            {
                double edge = Math.Max(0, extra + delta);
                homeClip.Rect = new Rect(edge, 0, Math.Max(0, scroll.ActualWidth - edge), scroll.ActualHeight);
                foreach (var move in railMoves) move(progress);
            }
            double railEdge = Math.Max(0, target.Left + delta);
            if (Mode == App.Mode.Chat)
            {
                // The resting inset can differ at the two ends of a slide.
                railEdge = railHost.Width * visible;
                AlignPast();
            }
            railClip.Rect = new Rect(0, 0, railEdge, workspace.ActualHeight);
        }, FinishRail);
    }

    /// A window too narrow for the open rail is widened for it, and has the width it was kept at again once the rail is hidden. Its left edge
    /// stays, with the button under the pointer, unless the screen ends first. Whether the window was sized.
    private bool MakeRoomForRail(bool open)
    {
        int now = HandSize().w, to = open ? Math.Max(now, SidebarFrom) : now > SidebarFrom ? now : Math.Min(now, Settings.Current.Width);
        if (to == now)
        {
            if (ScreenOf(OwnMonitor()) is var (work, scale)) HoldLeast(work, scale);
            return false;
        }
        makingRoom = open;
        try
        {
            SizeAcross(to, fromLeft: true);
            UpdateLayout();
        }
        finally
        {
            makingRoom = false;
        }
        KeepRoom();
        host.Tools.Layout();
        return true;
    }

    private void SlideBands(double delta, double field, double heading)
    {
        static Thickness Shift(Thickness at, double dx) => new(at.Left + dx, at.Top, at.Right, at.Bottom);
        // The first word loses the button's reserved space as the rail appears.
        // Only the home has independently moving blocks; other views flow with the page.
        bar.Margin = Shift(barAtRest, field);
        if (slidingHome)
        {
            foot.Margin = Shift(footAtRest, delta);
            searchLine.Margin = footLine.Margin = Shift(default, delta);
        }
        else
        {
            layout.Margin = Shift(layoutAtRest, delta);
            toolHead.Margin = Shift(headAtRest, heading);
        }
    }

    private void ClearRailMoves()
    {
        foreach (var move in railMoves) move(1);
        railMoves.Clear();
        railOffsets.Clear();
    }

    private void FinishRail()
    {
        revealRail.Stop();
        railVisible = null;
        pageFit.Matrix = Matrix.Identity;
        SlideBands(0, 0, 0);
        AlignPast();
        refitRailBoxes = null;
        ClearRailMoves();
        if (scroll.Clip == homeClip)
        {
            scroll.Clip = null;
            scroll.Margin = default;
            homeGrid.ClearValue(RenderTransformProperty);
        }
        railHost.Clip = null;
        if (railColumn.Width.Value == 0) railHost.Visibility = Visibility.Collapsed;
    }

    // The plates are separate visual children behind the blocks. Only a plate may
    // stretch; its live contents keep their own metrics, moving from the last frame.
    private Dictionary<object, (FrameworkElement Part, Rect Box)> RailBoxes()
    {
        Dictionary<object, (FrameworkElement, Rect)> boxes = [];
        if (!homeGrid.IsVisible) return boxes;
        int count = VisualTreeHelper.GetChildrenCount(homeGrid);
        for (int i = 0; i < count; i++)
        {
            if (VisualTreeHelper.GetChild(homeGrid, i) is not FrameworkElement part || part.ActualWidth <= 0) continue;
            var bounds = railVisible.HasValue && part.Clip is RectangleGeometry clip ? clip.Rect : new Rect(part.RenderSize);
            var rect = part.TransformToAncestor(workspace).TransformBounds(bounds);
            boxes[part.Tag ?? part] = (part, rect);
        }
        return boxes;
    }

    private void MoveRailBoxes(Dictionary<object, (FrameworkElement Part, Rect Box)> before, Dictionary<FrameworkElement, MatrixTransform>? offsets)
    {
        var after = RailBoxes();
        foreach (var (key, (part, target)) in after)
        {
            if (part.ReadLocalValue(RenderTransformProperty) != DependencyProperty.UnsetValue || part.Clip is not null) continue;
            Rect from;
            if (part is SmoothBorder)
            {
                // Plates are pooled by index. Joining or splitting a group can give
                // that index to another column; follow the blocks on this plate.
                from = Rect.Empty;
                foreach (var (id, block) in after)
                    if (block.Part is Grid && target.IntersectsWith(block.Box) && before.TryGetValue(id, out var was))
                        from.Union(was.Box);
                if (from.IsEmpty) continue;
            }
            else if (before.TryGetValue(key, out var old)) from = old.Box;
            else continue;
            bool plate = part is SmoothBorder or HomePlateLines;
            var transform = new MatrixTransform();
            var clip = !plate && from.Width != target.Width ? new RectangleGeometry() : null;
            if (!plate && (from.IntersectsWith(new Rect(workspace.RenderSize)) || target.IntersectsWith(new Rect(workspace.RenderSize))))
            {
                MoveRailDetails(before[key].Part, part, offsets);
                if (part is Grid block) MoveRailSelection(block, from.Width - target.Width);
            }
            part.RenderTransform = transform;
            if (clip is not null) part.Clip = clip;
            railMoves.Add(t =>
            {
                if (t >= 1)
                {
                    if (part.RenderTransform == transform) part.ClearValue(RenderTransformProperty);
                    if (clip is not null && part.Clip == clip) part.Clip = null;
                    return;
                }
                double width = ControlMotion.Between(from.Width, target.Width, t);
                var offset = (from.Location - target.Location) * (1 - t);
                transform.Matrix = new Matrix(plate ? width / target.Width : 1, 0, 0, 1, offset.X, offset.Y);
                if (clip is not null) clip.Rect = new Rect(0, 0, width, target.Height);
            });
        }
    }

    // The selected row paints its own background at the destination width. Give
    // just that ink the current width, without stretching the button or its text.
    private void MoveRailSelection(Grid block, double delta)
    {
        if (delta == 0 || sel < 0 || sel >= rows.Count) return;
        var row = rows[sel];
        if (!row.Selected || !block.IsAncestorOf(row) || row.ActualWidth <= 0 ||
            row.Background is not SolidColorBrush { Color.A: > 0 } fill) return;
        var at = row.TranslatePoint(default, block);
        double width = row.ActualWidth;
        if (Math.Abs(block.ActualWidth - row.ActualWidth - 2 * at.X) > 1) return;
        var fit = new ScaleTransform();
        var plane = new SmoothBorder
        {
            IsHitTestVisible = false,
            Background = fill,
            CornerRadius = row.CornerRadius,
            Margin = new Thickness(at.X, at.Y, at.X, 0),
            VerticalAlignment = VerticalAlignment.Top,
            Height = row.ActualHeight,
            RenderTransform = fit,
        };
        block.Children.Insert(0, plane);
        row.Background = Brushes.Transparent;
        railMoves.Add(t =>
        {
            if (t < 1)
            {
                fit.ScaleX = Math.Max(0, 1 + (1 - t) * delta / width);
                plane.Visibility = row.Selected ? Visibility.Visible : Visibility.Hidden;
                return;
            }
            block.Children.Remove(plane);
            if (row.Selected && row.Background == Brushes.Transparent) row.Background = fill;
        });
    }

    // Right-aligned actions and centred labels would otherwise jump by an entire
    // column's width change. Stop at an unchanged subtree or a different widget.
    private void MoveRailDetails(FrameworkElement old, FrameworkElement now, Dictionary<FrameworkElement, MatrixTransform>? offsets)
    {
        if (old.ActualWidth == now.ActualWidth && offsets is null) return;
        int count = VisualTreeHelper.GetChildrenCount(old);
        if (count != VisualTreeHelper.GetChildrenCount(now)) return;
        for (int i = 0; i < count; ++i)
        {
            if (VisualTreeHelper.GetChild(old, i) is not FrameworkElement a ||
                VisualTreeHelper.GetChild(now, i) is not FrameworkElement b || a.GetType() != b.GetType() || !b.IsVisible) continue;
            var diff = VisualTreeHelper.GetOffset(a) - VisualTreeHelper.GetOffset(b);
            if (Math.Abs(diff.Y) > 1 && b is not (Viewbox or StackPanel)) continue;
            var previousFrame = offsets?.GetValueOrDefault(a)?.Matrix ?? Matrix.Identity;
            double x = diff.X + previousFrame.OffsetX;
            // A fitted figure stays uniform. Only a decorative horizontal rule changes length.
            double ratio = b is GaugeBar or Viewbox && b.ActualWidth > 0 && a.ActualWidth > 0
                ? a.ActualWidth * previousFrame.M11 / b.ActualWidth : 1;
            double y = b is Viewbox ? diff.Y + previousFrame.OffsetY : 0;
            var value = b.ReadLocalValue(RenderTransformProperty);
            if ((x != 0 || y != 0 || ratio != 1) && (value == DependencyProperty.UnsetValue || value is TranslateTransform))
            {
                var shift = railOffsets[b] = new MatrixTransform();
                Transform during = value is TranslateTransform own ? new TransformGroup { Children = { own, shift } } : shift;
                b.RenderTransform = during;
                railMoves.Add(t =>
                {
                    if (t < 1)
                    {
                        double length = ControlMotion.Between(ratio, 1, t);
                        shift.Matrix = new Matrix(length, 0, 0, b is Viewbox ? length : 1, x * (1 - t), y * (1 - t));
                    }
                    else if (b.RenderTransform == during)
                    {
                        if (value is Transform previous) b.RenderTransform = previous;
                        else b.ClearValue(RenderTransformProperty);
                    }
                });
            }
            if (b is TextBlock or StackPanel && b.Clip is null && a.ActualWidth < b.ActualWidth)
            {
                double width = a.ActualWidth;
                var cut = new RectangleGeometry();
                b.Clip = cut;
                railMoves.Add(t =>
                {
                    if (t < 1) cut.Rect = new Rect(0, 0, ControlMotion.Between(width, b.ActualWidth, t), b.ActualHeight);
                    else if (b.Clip == cut) b.Clip = null;
                });
            }
            if (b is not (TextBlock or Image)) MoveRailDetails(a, b, offsets);
        }
    }
}
