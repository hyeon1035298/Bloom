using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Bloom.Ui;

/// The view scrolls to its destination in one layout pass. Only the picture travels there, so a chat scrolled
/// away from the end has left it before the next words come in. Wheel and chat share a track per scroller.
internal sealed class ScrollGlide(bool across)
{
    private const double Line = 32; // dip: three lines, the usual setting, are 96
    private static readonly DependencyProperty GlideProperty = DependencyProperty.RegisterAttached("Glide", typeof(ScrollGlide), typeof(ScrollGlide));
    private static bool listening;

    private readonly MotionTrack track = new();
    private TranslateTransform? shift;
    private double? asked; // several wheel messages can come before layout applies the first one's offset
    private double target;

    /// The wheel before ScrollViewer handles it as just a direction. A key and a request to show a particular
    /// element need its final position: BringIntoView measures through the transform.
    public static void Listen()
    {
        if (listening) return;
        listening = true;
        EventManager.RegisterClassHandler(typeof(ScrollViewer), UIElement.MouseWheelEvent, new MouseWheelEventHandler(Turn));
        EventManager.RegisterClassHandler(typeof(ScrollViewer), UIElement.PreviewKeyDownEvent, new KeyEventHandler((s, _) => End((ScrollViewer)s)));
        EventManager.RegisterClassHandler(typeof(ScrollContentPresenter), FrameworkElement.RequestBringIntoViewEvent,
            new RequestBringIntoViewEventHandler((s, _) =>
            {
                if (((ScrollContentPresenter)s).ScrollOwner is { } owner) End(owner);
            }));
    }

    /// Windows gives lines per notch, or -1 for a page. A touchpad or fine wheel sends parts of a notch.
    internal static double Distance(int delta, int lines, double page) =>
        -delta / (double)Mouse.MouseWheelDeltaForOneLine * (lines < 0 ? page : lines * Line);

    private static void Turn(object sender, MouseWheelEventArgs e)
    {
        var view = (ScrollViewer)sender;
        // A virtual list can still travel by pixels. Only a view with its own scroll units must opt out.
        bool pixels = view.TemplatedParent is ItemsControl items && VirtualizingPanel.GetScrollUnit(items) == ScrollUnit.Pixel;
        if (view.TemplatedParent is TextBoxBase || (view.CanContentScroll && !pixels) || view.ScrollableHeight <= 0
            || view.VerticalScrollBarVisibility == ScrollBarVisibility.Disabled || view.Content is not FrameworkElement
            || Keyboard.Modifiers != ModifierKeys.None) return;
        e.Handled = true;
        Wheel(view, e.Delta);
    }

    public static void Wheel(ScrollViewer view, int delta, bool across = false) =>
        By(view, Distance(delta, SystemParameters.WheelScrollLines, across ? view.ViewportWidth : view.ViewportHeight), Motion.Wheel, across: across);

    /// By a distance from the pending destination. Fine deltas redirect the same spring as a full notch.
    /// `from` is the offset seen before layout when WPF already followed the content to a new end.
    public static void By(ScrollViewer view, double distance, float pull, double? from = null, bool across = false)
    {
        if (distance == 0) return;
        if (view.GetValue(GlideProperty) is not ScrollGlide glide)
        {
            glide = new ScrollGlide(across);
            view.SetValue(GlideProperty, glide);
            view.ScrollChanged += glide.Scrolled;
        }
        glide.Go(view, glide.asked ?? from ?? (across ? view.HorizontalOffset : view.VerticalOffset), distance, pull);
    }

    /// At once, for a change of view or a jump by key or scrollbar.
    public static void End(ScrollViewer view)
    {
        if (view.GetValue(GlideProperty) is not ScrollGlide glide) return;
        glide.track.Stop();
        if (glide.shift is { } move) move.X = move.Y = 0;
        glide.asked = null;
    }

    /// Include the lines still on their way out when a list draws only what is in view.
    public static double Shift(ScrollViewer view) => (view.GetValue(GlideProperty) as ScrollGlide)?.shift?.Y ?? 0;

    private void Scrolled(object sender, ScrollChangedEventArgs e)
    {
        if (e.OriginalSource == sender && (across ? e.HorizontalChange : e.VerticalChange) != 0
            && track.Running && Math.Abs((across ? e.HorizontalOffset : e.VerticalOffset) - target) > 1)
            End((ScrollViewer)sender);
    }

    private void Go(ScrollViewer view, double from, double distance, float pull)
    {
        double to = Math.Clamp(from + distance, 0, across ? view.ScrollableWidth : view.ScrollableHeight);
        if (pull <= 0)
        {
            track.Stop();
            if (shift is { } move) move.X = move.Y = 0;
        }
        if (to == from) return;
        if (asked is null) view.Dispatcher.BeginInvoke(() => { asked = null; }, DispatcherPriority.Loaded);
        asked = target = to;
        if (across) view.ScrollToHorizontalOffset(to);
        else view.ScrollToVerticalOffset(to);
        if (pull <= 0 || view.Content is not FrameworkElement content) return;
        if (shift is null || content.RenderTransform != shift)
        {
            // A page that moves its own content keeps its transform and scrolls directly.
            if (content.ReadLocalValue(UIElement.RenderTransformProperty) != DependencyProperty.UnsetValue
                || !content.RenderTransform.Value.IsIdentity) return;
            track.Stop();
            if (shift is not null) shift.X = shift.Y = 0;
            content.RenderTransform = shift = new TranslateTransform();
        }
        var offset = across ? new Vector(shift.X + to - from, 0) : new Vector(0, shift.Y + to - from);
        track.MoveFrom(content, shift, offset, pull, viewport: !across && pull == Motion.Wheel ? view : null, target: to);
    }
}
