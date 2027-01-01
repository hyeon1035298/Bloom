using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

/// A moving picture of the app's windows on a made-up desktop (ClipStage), frame by frame (tools\whatsnew\pack.py packs the
/// folder): what it shows is the app itself, with a pointer over it. WPF's clock goes on by one frame for each picture taken, so
/// a movement takes as long in the clip as in the app, however long a picture takes.
internal sealed class ClipRecorder : IDisposable
{
    public const int Fps = 25;

    /// A press: a ring that grows from the pointer and fades, and the button held down for so long, in seconds and dip.
    private const double PressTime = 0.36, PressFrom = 7, PressTo = 21, HeldTime = 0.12;

    private const int SlideFrames = 6;

    private readonly ClipStage stage;
    private readonly string folder;
    private readonly SteppedTime time = new();
    private readonly string animation = Settings.Current.Animation;
    private readonly int fps = Settings.Current.AnimationFps;
    private readonly List<Task> saves = [];
    private BitmapSource? first, last;
    private List<UIElement> under = [];
    private (double Since, Point At)? pressed; // seconds since the press, and where it was
    private int count;

    /// The pointer's tip on the desktop, in dip; null: none is drawn.
    public Point? Pointer { get; private set; }

    /// How long the clip is so far.
    public double Seconds => (double)count / Fps;

    /// What is drawn over the windows, under the pointer.
    public Action<DrawingContext>? Over { get; set; }

    /// Done before each picture is taken.
    public Action? Each { get; set; }

    public ClipRecorder(ClipStage stage, string folder)
    {
        (this.stage, this.folder) = (stage, folder);
        Directory.CreateDirectory(folder);
        // every frame has its turn on the stepped clock, and things move as they do under a hand
        (Settings.Current.Animation, Settings.Current.AnimationFps) = ("on", 60);
        PageTurn.SinceForQa = _ => 0;
    }

    public void Dispose()
    {
        (Settings.Current.Animation, Settings.Current.AnimationFps) = (animation, fps);
        PageTurn.SinceForQa = null;
        time.Dispose();
    }

    /// `seconds` of what goes on by itself.
    public async Task Hold(double seconds)
    {
        for (int i = Frames(seconds); i > 0; i--) await Frame();
    }

    /// The pointer goes to `to` in `seconds`, slow at both ends; `with` is told where it is before each frame (a drag).
    public async Task Go(Point to, double seconds, Action<Point>? with = null)
    {
        var from = Pointer ?? to;
        int frames = Frames(seconds);
        for (int i = 1; i <= frames; i++)
        {
            double x = (double)i / frames;
            Pointer = from + (to - from) * (x * x * (3 - 2 * x));
            if (with is null) Hover();
            else with(Pointer.Value);
            await Frame();
        }
    }

    /// The pointer goes to a place in `el`: `x` and `y` are how far across it.
    public Task Go(FrameworkElement el, double seconds, double x = 0.5, double y = 0.5) =>
        Go(stage.Of(el, new Point(el.ActualWidth * x, el.ActualHeight * y)), seconds);

    /// A press on what is under the pointer, which does what it does; `then` follows in the same turn. `clicks`: 2 for the
    /// second of two presses.
    public async Task Press(Action? then = null, int clicks = 1)
    {
        Ring();
        Button(Mouse.PreviewMouseDownEvent, Mouse.MouseDownEvent, clicks);
        await Hold(HeldTime);
        ByPointer();
        Button(Mouse.PreviewMouseUpEvent, Mouse.MouseUpEvent, clicks);
        then?.Invoke();
        await Frame();
    }

    /// The button goes down where the pointer is for something `held` takes up itself (a drag).
    public async Task Grab(Action held)
    {
        Ring();
        await Frame();
        ByPointer();
        held();
        await Frame();
    }

    /// `text` typed letter by letter, `put` being told what is there so far.
    public async Task Type(string text, Action<string> put, double perSecond = 16)
    {
        double due = 0;
        for (int i = 1; i <= text.Length; i++)
        {
            put(text[..i]);
            for (due += Fps / perSecond; due >= 1; due--) await Frame();
        }
    }

    /// The window `window` goes to `to`, slow at both ends, while `come` comes in.
    public async Task Slide(FrameworkElement window, Point to, FrameworkElement? come = null)
    {
        var from = stage.PlaceOf(window);
        for (int i = 1; i <= SlideFrames; i++)
        {
            double x = (double)i / SlideFrames, part = x * x * (3 - 2 * x);
            stage.Move(window, from + (to - from) * part);
            if (come is not null) stage.Fade(come, part);
            await Frame();
        }
    }

    /// Waits for `done` while the clip stands still.
    public static async Task Until(Func<bool> done)
    {
        for (int i = 0; i < 200 && !done(); i++) await Task.Delay(50);
    }

    /// The pointer gone from the picture, as if it had never been over anything.
    public void Leave()
    {
        Pointer = null;
        Hover();
    }

    /// Fades back to the first frame in `seconds`, and ends the clip.
    public async Task End(double seconds)
    {
        int frames = Frames(seconds);
        for (int i = 1; i < frames; i++) Save(Blend(last!, first!, (double)i / frames));
        await Task.WhenAll(saves);
        await File.WriteAllTextAsync(Path.Combine(folder, "meta.json"), $"{{\"fps\": {Fps}, \"count\": {count}}}");
    }

    private void Ring() => pressed = Pointer is { } at ? (0, at) : null;

    private static int Frames(double seconds) => Math.Max(1, (int)Math.Round(seconds * Fps));

    /// One more frame, 1 / Fps s on.
    private async Task Frame()
    {
        ByPointer();
        await time.Step(1.0 / Fps);
        if (pressed is { } press) pressed = press.Since + 1.0 / Fps is var now && now < PressTime ? (now, press.At) : null;
        Each?.Invoke();
        last = Draw();
        first ??= last;
        Save(last);
    }

    private void Save(BitmapSource picture)
    {
        string file = Path.Combine(folder, $"f{count++:0000}.png");
        saves.Add(Task.Run(() =>
        {
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(picture));
            using var stream = File.Create(file);
            png.Save(stream);
        }));
    }

    private RenderTargetBitmap Draw() => stage.Draw(dc =>
    {
        Over?.Invoke(dc);
        if (Pointer is { } at) DrawPointer(dc, at);
    });

    /// Windows' arrow, light with a dark rim, its tip at `at`.
    private void DrawPointer(DrawingContext dc, Point at)
    {
        if (pressed is { } press)
        {
            double x = press.Since / PressTime;
            var ring = new SolidColorBrush(Color.FromRgb(0x8A, 0xC4, 0xFF)) { Opacity = 0.9 * (1 - x) };
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0x8A, 0xC4, 0xFF)) { Opacity = 0.22 * (1 - x) }, new Pen(ring, 2), press.At, PressFrom + (PressTo - PressFrom) * x, PressFrom + (PressTo - PressFrom) * x);
        }
        var arrow = Geometry.Parse("M0,0 L0,17 L4.2,13.2 L7,19.6 L9.8,18.4 L7.1,12.2 L12.6,12.2 Z").Clone();
        arrow.Transform = new MatrixTransform(1.15, 0, 0, 1.15, at.X, at.Y);
        dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF5)), new Pen(new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x24)), 1.3) { LineJoin = PenLineJoin.Round }, arrow);
    }

    private static RenderTargetBitmap Blend(BitmapSource from, BitmapSource to, double part)
    {
        var all = new Rect(0, 0, from.PixelWidth, from.PixelHeight);
        var both = new DrawingVisual();
        using (var dc = both.RenderOpen())
        {
            dc.DrawImage(from, all);
            dc.PushOpacity(part);
            dc.DrawImage(to, all);
        }
        var picture = new RenderTargetBitmap(from.PixelWidth, from.PixelHeight, 96, 96, PixelFormats.Pbgra32);
        picture.Render(both);
        picture.Freeze();
        return picture;
    }

    /// What the pointer comes over and leaves is told so, as by a mouse.
    private void Hover()
    {
        var now = new List<UIElement>();
        if (Pointer is { } at)
            for (DependencyObject? el = stage.Hit(at); el is not null; el = VisualTreeHelper.GetParent(el))
                if (el is UIElement one) now.Add(one);
        void Tell(UIElement el, RoutedEvent what) => el.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = what });
        var gone = under.Except(now).ToList();
        var come = now.Except(under).Reverse().ToList();
        under = now;
        foreach (var el in gone) Tell(el, Mouse.MouseLeaveEvent);
        foreach (var el in come) Tell(el, Mouse.MouseEnterEvent);
    }

    private void Button(RoutedEvent first, RoutedEvent then, int clicks)
    {
        if (Pointer is not { } at) return;
        var on = stage.Hit(at);
        foreach (var what in new[] { first, then })
        {
            var e = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = what };
            if (clicks > 1) typeof(MouseButtonEventArgs).GetProperty(nameof(e.ClickCount))!.SetValue(e, clicks);
            on?.RaiseEvent(e);
        }
    }

    /// What is done next is the pointer's doing (Motion.ByPointer).
    private static void ByPointer() => typeof(InputManager).GetProperty(nameof(InputManager.MostRecentInputDevice))!.SetValue(InputManager.Current, Mouse.PrimaryDevice);

    /// WPF's own time, which goes on only when it is told to. WPF keeps the clock its tests use to itself.
    private sealed class SteppedTime : IDisposable
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        private readonly object manager, kept, hand;
        private readonly PropertyInfo clock, now;

        public SteppedTime()
        {
            var core = typeof(Clock).Assembly;
            object context = core.GetType("System.Windows.Media.MediaContext", true)!.GetMethod("From", Any)!.Invoke(null, [Dispatcher.CurrentDispatcher])!;
            manager = context.GetType().GetProperty("TimeManager", Any)!.GetValue(context)!;
            clock = manager.GetType().GetProperty("Clock", Any)!;
            kept = clock.GetValue(manager)!;
            hand = Activator.CreateInstance(manager.GetType().GetNestedType("TestTimingClock", Any)!, true)!;
            now = hand.GetType().GetProperty("CurrentTime", Any)!;
            now.SetValue(hand, core.GetType("System.Windows.Media.Animation.IClock", true)!.GetProperty("CurrentTime", Any)!.GetValue(kept));
            clock.SetValue(manager, hand);
        }

        public void Dispose() => clock.SetValue(manager, kept);

        /// `seconds` on, with everything that moves in its new place.
        public async Task Step(double seconds)
        {
            now.SetValue(hand, (TimeSpan)now.GetValue(hand)! + TimeSpan.FromSeconds(seconds));
            var drawn = new TaskCompletionSource();
            void Next(object? sender, EventArgs e)
            {
                CompositionTarget.Rendering -= Next;
                drawn.TrySetResult();
            }
            CompositionTarget.Rendering += Next;
            await drawn.Task;
            await Dispatcher.Yield(DispatcherPriority.ContextIdle); // the timers that are due have their turn too
        }
    }
}
