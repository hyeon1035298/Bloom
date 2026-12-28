using System;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Bloom.Core;
using Bloom.Native;

namespace Bloom.Ui;

/// While a picture travels, its control still lays out, takes input and follows the same track. Giving the
/// picture up at any point reveals that control at its current position, without another layout.
internal sealed class MotionPicture(FrameworkElement owner, Launcher window, double seconds, ScrollViewer? viewport) : IDisposable
{
    private const int MaxPixels = 4 * 1024 * 1024;
    private readonly MotionSurface surface = new();
    private bool showing;
    private const int MostFailures = 3; // a display that restarts can fail one movement; a machine without the calls fails each
    [ThreadStatic] private static bool unavailable;
    [ThreadStatic] private static int failures;
    [ThreadStatic] private static MotionPicture? active;
    [ThreadStatic] private static Action? completeRender;
    private HwndSource? host;
    private MotionSpring? spring;
    private MotionSpring? shown;
    private DispatcherOperation? pending;
    private double started = Motion.Time;
    private long began;
    private double destination;
    private double target;
    private bool firstStep;
    private bool disposed;
    private Point pointer;
    private readonly bool localOpacity = owner.ReadLocalValue(UIElement.OpacityProperty) != DependencyProperty.UnsetValue;

    public bool Disposed => disposed;

    // Keep WPF hit testing and a redirected wheel on the same spring as the displayed strip.
    public MotionSpring? Travel => destination == target && shown is { } current
        ? current.After(Stopwatch.GetElapsedTime(began).TotalSeconds) : null;

    public static MotionPicture? Start(FrameworkElement view, double seconds, ScrollViewer? viewport = null)
    {
        // The live movement keeps the display's own pace only from Windows 11 on, and both have to go together.
        if (unavailable || !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) || Settings.Current.AnimationFps != 0 || RenderOptions.ProcessRenderMode != RenderMode.SoftwareOnly
            || Window.GetWindow(view) is not Launcher window || !view.IsVisible || view.Opacity != 1
            || DependencyPropertyHelper.GetValueSource(view, UIElement.OpacityProperty) is { IsAnimated: true } or { IsExpression: true }
            || SystemParameters.IsRemoteSession || Glass.AwaitingFrame(window)) return null;
        active?.Dispose();
        if (active is not null) return null; // The last picture still covers a pending software frame.
        var picture = active = new MotionPicture(view, window, seconds, viewport);
        if (viewport is null) picture.Queue();
        return picture;
    }

    public void Redirect(MotionSpring next, double to)
    {
        if (disposed) return;
        spring = next;
        target = to;
        started = Motion.Time;
        if (showing) Queue();
        else firstStep = true;
    }

    public void Stepped()
    {
        // At the initial scroll offset the transformation exactly cancels the layout change.
        // Let the live list actually move before blocking the UI thread on a full strip read.
        if (!firstStep || disposed || spring is not { } from
            || Math.Abs(from.Offset.Y - owner.RenderTransform.Value.OffsetY) < 0.5) return;
        firstStep = false;
        Queue();
    }

    // Loaded only means WPF has submitted the batch. On the software renderer this dispatcher-local
    // barrier waits for the native render thread to finish presenting it. There is no public WPF
    // present event. If the runtime doesn't expose the barrier, leave the control live throughout.
    private static Action? PresentationBarrier()
    {
        var type = typeof(Visual).Assembly.GetType("System.Windows.Media.MediaContext");
        var context = type?.GetProperty("CurrentMediaContext", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null);
        return context is null ? null : type?.GetMethod("CompleteRender", BindingFlags.NonPublic | BindingFlags.Instance,
            Type.EmptyTypes)?.CreateDelegate<Action>(context);
    }

    private void Queue()
    {
        CompositionTarget.Rendering -= Ready;
        // Submit the live frame first. The background slices that finish a page must run before
        // we decide if it's safe to freeze it. A redirected wheel only needs the new layout.
        var priority = viewport is null && owner.RenderTransform is TranslateTransform
            ? DispatcherPriority.ContextIdle : DispatcherPriority.Loaded;
        pending ??= owner.Dispatcher.InvokeAsync(() => Ready(null, EventArgs.Empty), priority);
    }

    private void Ready(object? sender, EventArgs e)
    {
        pending = null;
        CompositionTarget.Rendering -= Ready;
        if (disposed || firstStep) return;
        if (!owner.IsArrangeValid || viewport is { IsArrangeValid: false }
            || viewport is not null && Math.Abs(viewport.VerticalOffset - target) > 1)
        {
            CompositionTarget.Rendering += Ready;
            return;
        }
        double elapsed = Motion.Time - started;
        if (elapsed >= seconds || !owner.IsVisible || owner.Opacity != (showing ? 0 : 1) || !Motion.Moves || Glass.AwaitingFrame(window)
            || PresentationSource.FromVisual(window) is not HwndSource source || Win32.HiddenFromCapture(source.Handle))
        {
            Dispose();
            return;
        }
        var transform = owner.RenderTransform;
        var move = transform as TranslateTransform;
        var grow = transform as MatrixTransform;
        if (move is null && grow is null)
        {
            Dispose();
            return;
        }
        var value = transform.Value;
        try
        {
            if (!showing && !DisplayAdapter.Accelerated(source.Handle)) return;
            if ((completeRender ??= PresentationBarrier()) is null)
            {
                unavailable = true;
                Dispose();
                return;
            }
            if (showing) owner.Opacity = 1;
            if (move is not null) move.X = move.Y = 0;
            if (grow is not null) grow.Matrix = Matrix.Identity;
            var dpi = VisualTreeHelper.GetDpi(owner);
            double scale = dpi.DpiScaleX * Theme.Scale;
            var origin = InWindow(owner, dpi);
            var clip = new Rect(0, 0, window.ActualWidth * dpi.DpiScaleX, window.ActualHeight * dpi.DpiScaleY);
            LinearGradientBrush? mask = null;
            Rect area;
            if (viewport is not null)
            {
                if (viewport.Template?.FindName("PART_ScrollContentPresenter", viewport) is not FrameworkElement rows) return;
                if (rows.OpacityMask is not null)
                {
                    if (rows.OpacityMask is not LinearGradientBrush { GradientStops.Count: 4 } fade) return;
                    mask = fade;
                }
                var first = InWindow(rows, dpi);
                clip.Intersect(new Rect(first, new Size(rows.ActualWidth * scale, rows.ActualHeight * scale)));
                area = clip;
                area.Union(Rect.Offset(clip, 0, -value.OffsetY * scale));
                if (shown is { } previous)
                {
                    // Include both the current and the resting positions of the old strip. It continues
                    // moving in DWM while the UI thread is preparing this one.
                    double dy = target - destination;
                    area.Union(Rect.Offset(clip, 0, -dy * scale));
                    area.Union(Rect.Offset(clip, 0, -(dy + previous.After(Stopwatch.GetElapsedTime(began).TotalSeconds).Offset.Y) * scale));
                }
            }
            else
            {
                area = VisualTreeHelper.GetDescendantBounds(owner);
                area.Union(new Rect(owner.RenderSize));
                area.Scale(scale, scale);
                area.Offset(origin.X, origin.Y);
                if (grow is null) area.Intersect(clip);
            }
            if (area.IsEmpty || area.Width <= 0 || area.Height <= 0 || area.Width * area.Height > MaxPixels) return;
            area = new Rect(new Point(Math.Floor(area.Left), Math.Floor(area.Top)), new Point(Math.Ceiling(area.Right), Math.Ceiling(area.Bottom)));
            if (grow is null && !window.ReadyForPicture(owner, (area.Top - origin.Y) / scale, (area.Bottom - origin.Y) / scale))
            {
                Dispose();
                return;
            }
            var image = Read(area, origin, scale);
            Point? corner = grow is null ? null : new Point(origin.X + owner.RenderTransformOrigin.X * owner.ActualWidth * scale,
                origin.Y + owner.RenderTransformOrigin.Y * owner.ActualHeight * scale);
            if (!showing) surface.Attach(source.Handle);
            long now = Stopwatch.GetTimestamp();
            if (shown is { } last)
            {
                var frame = last.After(Stopwatch.GetElapsedTime(began, now).TotalSeconds);
                spring = new MotionSpring(new(0, (float)(frame.Offset.Y + target - destination), 0, 0), frame.Velocity, Motion.Wheel);
            }
            else if (spring is { } first) spring = first.After(elapsed);
            surface.Show(image, area, clip, seconds - elapsed, value, corner, spring, scale, mask, now);
            if (disposed) return; // a window message let in by the calls above can end the movement
            (shown, began, destination) = (spring, now, target);
            owner.Opacity = 0;
            if (showing) return;
            showing = true;
            failures = 0;
            host = source;
            pointer = Mouse.GetPosition(window);
            source.AddHook(Messages);
            source.Disposed += Closed;
            window.IsVisibleChanged += Hidden;
            window.LocationChanged += Cancel;
            window.SizeChanged += Cancel;
            window.DpiChanged += Cancel;
            window.PreviewKeyDown += Cancel;
            window.PreviewMouseDown += Cancel;
            window.PreviewMouseMove += Moved;
            if (viewport is null) window.PreviewMouseWheel += Cancel;
            Theme.Changed += Dispose;
            Theme.ScaleChanged += Scale;
        }
        catch (Exception ex)
        {
            unavailable = ++failures >= MostFailures;
            Log.Error("motion picture", ex);
            Dispose();
        }
        finally
        {
            if (showing && owner.Opacity != 0) Dispose();
            if (move is not null) (move.X, move.Y) = (value.OffsetX, value.OffsetY);
            if (grow is not null) grow.Matrix = value;
        }
    }

    private Point InWindow(FrameworkElement element, DpiScale dpi)
    {
        var p = element.TranslatePoint(default, window);
        return new Point(p.X * dpi.DpiScaleX, p.Y * dpi.DpiScaleY);
    }

    private RenderTargetBitmap Read(Rect area, Point origin, double scale)
    {
        // Render once into the final crop instead of rasterizing a VisualBrush and sampling it again.
        // WPF includes this visual's offset in its parent. Ready restores the transform after the read.
        var shift = (origin - area.TopLeft) / scale - VisualTreeHelper.GetOffset(owner);
        if (owner.RenderTransform is TranslateTransform move) (move.X, move.Y) = (shift.X, shift.Y);
        else ((MatrixTransform)owner.RenderTransform).Matrix = new Matrix(1, 0, 0, 1, shift.X, shift.Y);
        var result = new RenderTargetBitmap((int)area.Width, (int)area.Height, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        result.Render(owner);
        return result;
    }

    private void Cancel(object? sender, EventArgs e) => Dispose();
    private void Moved(object sender, MouseEventArgs e)
    {
        // A wheel notch often nudges the mouse. Let hover catch up on landing inside the system's
        // drag rectangle; measure from the original anchor so a deliberate slow move still takes over.
        Vector delta = e.GetPosition(window) - pointer;
        if (delta == default || viewport is not null && Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        Dispose();
    }
    private void Scale(double before, double after) => Dispose();

    private void Restore()
    {
        if (localOpacity) owner.Opacity = 1;
        else owner.ClearValue(UIElement.OpacityProperty);
    }

    private void Hidden(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!window.IsVisible) Closed(sender, EventArgs.Empty);
    }

    private void Closed(object? sender, EventArgs e)
    {
        Dispose();
        Release();
    }

    private nint Messages(nint hwnd, int message, nint wp, nint lp, ref bool handled)
    {
        const int Paint = 0x000F, DisplayChanged = 0x007E, CompositionChanged = 0x031E;
        if (message is DisplayChanged or CompositionChanged || message == Paint && !surface.Valid) Dispose();
        return 0;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        pending?.Abort();
        pending = null;
        CompositionTarget.Rendering -= Ready;
        if (showing)
        {
            showing = false;
            if (host is { IsDisposed: false }) host.RemoveHook(Messages);
            window.LocationChanged -= Cancel;
            window.SizeChanged -= Cancel;
            window.DpiChanged -= Cancel;
            window.PreviewKeyDown -= Cancel;
            window.PreviewMouseDown -= Cancel;
            window.PreviewMouseMove -= Moved;
            if (viewport is null) window.PreviewMouseWheel -= Cancel;
            Theme.Changed -= Dispose;
            Theme.ScaleChanged -= Scale;
            Restore();
            // A key, a new result set or a pointer interruption needs the same handoff as a natural
            // landing. Removing the source here leaves an empty list until WPF actually paints.
            if (host is { IsDisposed: false } && window.IsVisible && window.WindowState != WindowState.Minimized
                && !Glass.AwaitingFrame(window) && surface.Valid)
            {
                CompositionTarget.Rendering += Returning;
                return;
            }
        }
        Release();
    }

    private void Returning(object? sender, EventArgs e)
    {
        CompositionTarget.Rendering -= Returning;
        pending = window.Dispatcher.InvokeAsync(() =>
        {
            pending = null;
            try { completeRender!(); }
            catch (Exception ex)
            {
                unavailable = true;
                Log.Error("motion handoff", ex);
            }
            finally { Release(); }
        }, DispatcherPriority.Loaded);
    }

    private void Release()
    {
        if (active != this) return;
        active = null;
        if (host is not null)
        {
            CompositionTarget.Rendering -= Returning;
            pending?.Abort();
            host.Disposed -= Closed;
            host = null;
            window.IsVisibleChanged -= Hidden;
        }
        surface.Dispose();
    }
}
