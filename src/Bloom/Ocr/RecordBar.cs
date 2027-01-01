using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Bloom.Native;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.Ocr;

/// 화면 녹화's bar. Before it starts: 녹화 시작, the two sounds (시스템 소리 · 마이크, kept for next time) and cancel;
/// while it records: a red dot, the time and 정지. With the island or Pill taskbar (RecordSurface) it is a pill that
/// floats clear of the taskbar as it is once all the way out: under it at the top, a little over it at the bottom, so
/// the taskbar coming out never covers it; with Windows' own taskbar it is a bar under the area. One transparent window
/// holds the shape, which changes size inside it; the window is kept out of screen captures, so it is never in the
/// video.
internal sealed class RecordBar : Window
{
    public event Action? StartClicked, FinishRequested;

    /// The sounds picked: (system, microphone).
    public event Action<bool, bool>? SoundsChanged;

    public bool SystemAudio => systemKey.On;
    public bool Mic => micKey.On;

    private readonly MotionTrack fade = new();
    private bool closed;
    private static readonly IEasingFunction Ease = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 6 }; // close to the design's cubic-bezier(0.22, 1, 0.36, 1)

    /// Between the taskbar's edge and the pill (DIP).
    private const double Clear = 8;

    /// The window's room around the shape for its shadow (DIP): above, and below where the shadow falls.
    private const double Above = 4, Below = 32;

    private readonly RecordSurface surface;
    private readonly ScreenRect area;
    private readonly Palette ink;
    private readonly bool capsule; // the island's and the pill's bar is round at the ends
    private readonly bool bottom; // over a taskbar at the bottom: it keeps its bottom edge as it changes size
    private readonly double scale;
    private readonly SmoothBorder shape;
    private readonly Grid layers, menu, rec;
    private readonly ToggleKey systemKey, micKey;
    private readonly TextBlock time;
    private readonly Size menuSize, recSize;
    private readonly Stopwatch clock = new();
    private readonly SmoothBorder dot;
    private readonly MinimizedWatch visibility;
    private AnimationClock? beat;
    private bool recording;
    private readonly DispatcherTimer tick = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer raise = new() { Interval = TimeSpan.FromSeconds(1) };

    /// The window property Pill taskbar reads (PointerOnHolder in its mod).
    private const string HoldRevealProp = "PillTaskbar.HoldReveal";

    public RecordBar(RecordSurface surface, ScreenRect area, Palette ink, bool systemAudio, bool mic)
    {
        this.surface = surface;
        this.area = area;
        capsule = surface.Kind != RecordSurfaceKind.Plain;
        if (!capsule) ink = DrawTheme.Recording();
        this.ink = ink;
        bottom = surface.Bottom;
        scale = ScaleAt(Anchor(surface, area));

        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = -32000;
        Top = -32000;
        UseLayoutRounding = true;

        systemKey = SoundKey(Tr("시스템 소리", "System Audio"), G.Volume, systemAudio);
        micKey = SoundKey(Tr("마이크", "Microphone"), Microphone, mic);
        var start = ActionButton.Primary(Tr("녹화 시작", "Start Recording"), '\uE7C8', () => StartClicked?.Invoke(), ink);
        start.ToolTip = Tr("시작 (Enter), 3초 뒤 녹화합니다", "Start (Enter), recording starts in 3 seconds");
        var size = Theme.T($"{area.Width} × {area.Height}", TextSize.Aside, ink.TextDim, ellipsis: false);
        size.Margin = new Thickness(6, 0, 4, 0);
        menu = Row(size, Separator(), systemKey, Gap(4), micKey, Separator(), start, Gap(4), CancelButton());
        time = Time();
        dot = Dot(8);
        rec = RecordingRow();

        layers = new Grid { Margin = new Thickness(capsule ? 8 : 5, 0, capsule ? 8 : 5, 0) };
        layers.Children.Add(menu);
        layers.Children.Add(rec);
        var inside = new RectangleGeometry();
        shape = new SmoothBorder
        {
            Background = ink.Popup,
            BorderBrush = ink.PopupLine,
            BorderThickness = new Thickness(1),
            CornerRadius = Radii.Menu,
            Child = new Grid { Clip = inside, Children = { layers } },
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = bottom ? VerticalAlignment.Bottom : VerticalAlignment.Top,
            Margin = bottom ? new Thickness(0, 0, 0, Below) : new Thickness(0, Above, 0, 0),
        };
        shape.LiftSoft(GlassLook.Window(ink.Dark).Notice);
        // what the shape holds is clipped to the shape as it grows and shrinks, but the shape itself is not: its shadow
        // is drawn around it
        shape.SizeChanged += (_, _) =>
        {
            if (capsule) shape.CornerRadius = new CornerRadius(shape.ActualHeight / 2);
            var edge = shape.BorderThickness;
            inside.Rect = new Rect(-edge.Left, -edge.Top, shape.ActualWidth, shape.ActualHeight);
        };

        menuSize = Measure(menu, capsule ? 48 : 52);
        recSize = Measure(rec, capsule ? 40 : 52);
        Content = shape;

        // the window: wide and tall enough for every shape it takes, with room for the shadow
        Width = Math.Max(menuSize.Width, recSize.Width) + 48;
        Height = menuSize.Height + Above + Below;

        // where it starts: nothing shown yet, the menu's size; it fades in
        shape.Width = menuSize.Width;
        shape.Height = menuSize.Height;
        shape.Opacity = 0;
        menu.Opacity = 0;
        rec.Opacity = 0;
        rec.IsEnabled = rec.IsHitTestVisible = false;

        SourceInitialized += (_, _) =>
        {
            IntPtr h = new WindowInteropHelper(this).Handle;
            Glass.ToolWindow(this);
            Win32.HideFromCapture(h);
            // Pill taskbar: the pointer on the bar doesn't bring the hidden taskbar out (the island and the edge stay as
            // they are); gone with the window
            SetPropW(h, HoldRevealProp, new IntPtr(1));
            Place();
            raise.Start();
        };
        // the taskbar and its island come to the front as they change: the bar keeps above them
        raise.Tick += (_, _) => Win32.SetWindowPos(new WindowInteropHelper(this).Handle, Win32.HWND_TOPMOST, 0, 0, 0, 0,
            Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
        Closing += (_, _) => RemovePropW(new WindowInteropHelper(this).Handle, HoldRevealProp);
        Closed += (_, _) =>
        {
            closed = true;
            raise.Stop();
            // Closing the controls from outside is Cancel during setup and Stop during recording.
            // Saving and the bar's own exit have already disabled both rows.
            bool finish = menu.IsHitTestVisible || rec.IsHitTestVisible;
            Saving();
            if (finish) FinishRequested?.Invoke();
        };
        // moved onto a monitor of another scale, WPF resizes it by the ratio: put it back where it belongs
        DpiChanged += (_, _) => Place();
        Loaded += (_, _) =>
        {
            if (menu.IsEnabled) Fade(1, 0);
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Escape)
            {
                FinishRequested?.Invoke();
                e.Handled = true;
            }
            else if (e.Key == System.Windows.Input.Key.Enter && menu.IsHitTestVisible && !TutorialParts.TakesEnter(Keyboard.FocusedElement))
            {
                StartClicked?.Invoke();
                e.Handled = true;
            }
        };
        tick.Tick += (_, _) => ShowTime();
        visibility = new MinimizedWatch(dot, FollowRecording);
        dot.IsVisibleChanged += (_, _) => FollowRecording();
    }

    /// The countdown: the shape takes its recording look, the time at 00:00, faint.
    public void Counting()
    {
        menu.IsEnabled = menu.IsHitTestVisible = false;
        time.Opacity = 0.5;
        FitRecordingRow();
        rec.IsEnabled = rec.IsHitTestVisible = true;
        Fade(0, 1);
    }

    /// Recording from now: the time runs, the dot beats.
    public void Recording()
    {
        clock.Restart();
        time.Opacity = 1;
        ShowTime();
        recording = true;
        FollowRecording();
    }

    // The stopwatch keeps elapsed time even when the bar has no frames to draw.
    private void FollowRecording()
    {
        tick.IsEnabled = recording && dot.IsVisible && !visibility.Minimized;
        bool pulse = tick.IsEnabled && Motion.Moves;
        if (pulse != (beat is not null)) Motion.Repeat(dot, OpacityProperty, ref beat, pulse ? Beat() : null);
    }

    /// The dot's beat is a slow fade that runs for as long as the recording does: this many frames a second look the
    /// same on a dot this small and leave the compositor idle between them (설정 > 애니메이션's rate when that is lower).
    private const int BeatFps = 15;

    private static DoubleAnimation Beat()
    {
        var beat = new DoubleAnimation(1, 0.35, TimeSpan.FromMilliseconds(1200)) { AutoReverse = true, EasingFunction = Ease };
        Timeline.SetDesiredFrameRate(beat, BeatFps);
        return beat;
    }

    /// The recording is being finished: the time stops, 정지 can't be pressed twice.
    public void Saving()
    {
        recording = false;
        FollowRecording();
        rec.IsEnabled = rec.IsHitTestVisible = false;
    }

    public TimeSpan Elapsed => clock.Elapsed;

    /// QA: one still state without ever showing the window or starting a timer.
    internal FrameworkElement Sample(bool recording)
    {
        Content = null;
        var size = recording ? recSize : menuSize;
        (shape.Width, shape.Height) = (size.Width, size.Height);
        shape.Margin = default;
        shape.Opacity = 1;
        menu.Opacity = recording ? 0 : 1;
        rec.Opacity = recording ? 1 : 0;
        time.Text = "01:24";
        return shape;
    }

    /// Fades out and is gone.
    public async Task Leave()
    {
        if (closed) return;
        Saving();
        menu.IsEnabled = menu.IsHitTestVisible = false;
        var gone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Fade(0, 0, gone.SetResult);
        await gone.Task;
        if (!closed) Close();
    }

    private void Fade(double choices, double recording, Action? done = null)
    {
        double card = shape.Opacity, before = menu.Opacity, after = rec.Opacity;
        double target = Math.Max(choices, recording);
        fade.Play(shape, target == 0 ? Motion.ExitMs : Motion.QuickMs, t =>
        {
            shape.Opacity = card + (target - card) * t;
            menu.Opacity = before + (choices - before) * t;
            rec.Opacity = after + (recording - after) * t;
        }, done, fade: true);
    }

    private void ShowTime()
    {
        var t = clock.Elapsed;
        time.Text = t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss", System.Globalization.CultureInfo.InvariantCulture) : t.ToString(@"mm\:ss", System.Globalization.CultureInfo.InvariantCulture);
    }

    // Only the shell and its clip shrink. Undo their scale on the two rows, keeping the lettering
    // at its natural size. The recording layout takes over once, when the shell has reached it.
    private void FitRecordingRow()
    {
        var shell = new ScaleTransform();
        var text = new ScaleTransform();
        shape.RenderTransformOrigin = new Point(0.5, bottom ? 1 : 0);
        layers.RenderTransformOrigin = new Point(0.5, 0.5);
        shape.RenderTransform = shell;
        layers.RenderTransform = text;
        new MotionTrack().Settle(shape, 1, left =>
        {
            if (left == 0)
            {
                shape.ClearValue(RenderTransformProperty);
                layers.ClearValue(RenderTransformProperty);
                (shape.Width, shape.Height) = (recSize.Width, recSize.Height);
                return;
            }
            shell.ScaleX = (recSize.Width + (menuSize.Width - recSize.Width) * left) / menuSize.Width;
            double shift = Math.Round((menuSize.Height - recSize.Height) * (1 - left) * scale / 2) / scale;
            shell.ScaleY = 1 - 2 * shift / menuSize.Height;
            text.ScaleX = 1 / shell.ScaleX;
            text.ScaleY = 1 / shell.ScaleY;
        });
    }

    // ── where it goes ──────────────────────────────────────────────────────────────────────────

    /// The point the window is placed by (physical): the middle of the island or pill at the taskbar's edge once it is
    /// out, the area's bottom middle for the plain bar.
    private static Point Anchor(RecordSurface s, ScreenRect area) => s.Kind switch
    {
        RecordSurfaceKind.Island or RecordSurfaceKind.Pill => new Point(s.Box.X + s.Box.Width / 2, s.Edge),
        _ => new Point(area.X + area.Width / 2.0, area.Y + area.Height),
    };

    private void Place()
    {
        IntPtr h = new WindowInteropHelper(this).Handle;
        int w = (int)Math.Round(Width * scale), hgt = (int)Math.Round(Height * scale);
        var at = Anchor(surface, area);
        int x = (int)Math.Round(at.X - w / 2.0), y;
        if (capsule) y = FloatTop(bottom, at.Y, scale, hgt);
        else
        {
            var work = WorkArea(at);
            int bar = (int)Math.Round((menuSize.Height + 8) * scale), gap = (int)Math.Round(6 * scale);
            y = PlainTop(area, work, bar, gap) - (int)Math.Round(Above * scale);
            x = Math.Clamp(x, work.X, Math.Max(work.X, work.X + work.Width - w));
        }
        Win32.SetWindowPos(h, Win32.HWND_TOPMOST, x, y, w, hgt, Win32.SWP_NOACTIVATE);
    }

    /// The floating pill's window top (physical) for a taskbar edge at `edge`: the shape `Clear` DIPs under a taskbar at
    /// the top, or that much over one at the bottom; `height` is the window's, shadow room and all.
    internal static int FloatTop(bool bottom, double edge, double scale, int height) => bottom
        ? (int)Math.Round(edge + (Below - Clear) * scale) - height
        : (int)Math.Round(edge + (Clear - Above) * scale);

    /// The plain bar's top (physical): under the area, else over it, else inside its bottom, inside the work area.
    internal static int PlainTop(ScreenRect area, ScreenRect work, int bar, int gap)
    {
        int below = area.Y + area.Height + gap, above = area.Y - gap - bar;
        if (below + bar <= work.Y + work.Height) return below;
        if (above >= work.Y) return above;
        return Math.Max(work.Y, area.Y + area.Height - gap - bar);
    }

    private static ScreenRect WorkArea(Point at)
    {
        IntPtr mon = Win32.MonitorFromPoint(new Win32.POINT { X = (int)at.X, Y = (int)Math.Min(at.Y, at.Y - 1) }, Win32.MONITOR_DEFAULTTONEAREST);
        var info = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        Win32.GetMonitorInfo(mon, ref info);
        var r = info.rcWork;
        return new ScreenRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
    }

    private static double ScaleAt(Point at)
    {
        IntPtr mon = Win32.MonitorFromPoint(new Win32.POINT { X = (int)at.X, Y = (int)at.Y - 1 }, Win32.MONITOR_DEFAULTTONEAREST);
        return Win32.GetDpiForMonitor(mon, 0, out uint dpi, out _) == 0 && dpi > 0 ? dpi / 96.0 : 1;
    }

    // ── the parts ──────────────────────────────────────────────────────────────────────────────

    private static Size Measure(FrameworkElement content, double height)
    {
        content.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return new Size(Math.Ceiling(content.DesiredSize.Width) + 2 * 8 + 2, height);
    }

    private static Grid Row(params UIElement[] parts)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var p in parts) sp.Children.Add(p);
        var g = new Grid();
        g.Children.Add(sp);
        return g;
    }

    private Grid RecordingRow()
    {
        dot.Margin = new Thickness(6, 0, 8, 0);
        var stop = ActionButton.Primary(Tr("정지", "Stop"), G.Stop, () => FinishRequested?.Invoke(), ink);
        stop.Margin = new Thickness(ActionButton.Gap, 0, 0, 0);
        return Row(dot, time, Separator(),
            SoundGlyph(systemKey, G.Volume, Tr("시스템 소리", "System Audio")),
            SoundGlyph(micKey, Microphone, Tr("마이크", "Microphone")), stop);
    }

    private SmoothBorder Dot(double size) => new()
    {
        Width = size,
        Height = size,
        CornerRadius = new CornerRadius(size / 2),
        Background = ink.Danger,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private TextBlock Time()
    {
        var t = Theme.T("00:00", 14, ink.Text, Theme.Semi, false);
        Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular);
        t.MinWidth = 60;
        t.Margin = new Thickness(0, 0, 4, 0);
        return t;
    }

    private ToggleKey SoundKey(string name, char glyph, bool on)
    {
        var key = new ToggleKey(name, on, glyph, ink);
        key.Changed += _ => SoundsChanged?.Invoke(SystemAudio, Mic);
        TutorialParts.TabStop(key, key.CornerRadius);
        TutorialParts.Keys(key, key.Toggle, enter: true);
        return key;
    }

    /// The recorder takes the sounds at start, not at the time the bar opened. Once recording
    /// they are indicators only: changing either stream would mean a new file.
    private FrameworkElement SoundGlyph(ToggleKey key, char glyph, string name)
    {
        var mark = Theme.Glyph(glyph, 14, ink.Text);
        var place = new SmoothBorder { Width = 28, Height = 28, Role = () => Radii.Control(28), Child = mark };
        void Show(bool on)
        {
            place.Background = on ? ink.TileOn : Brushes.Transparent;
            mark.Foreground = on ? ink.Text : ink.TextFaint;
            mark.Opacity = on ? 1 : 0.55;
            place.ToolTip = name + " (" + (on ? Tr("켜짐", "On") : Tr("꺼짐", "Off")) + ")";
        }
        key.Changed += Show;
        Show(key.On);
        return place;
    }

    private InvokeBorder CancelButton()
    {
        var button = new InvokeBorder(() => FinishRequested?.Invoke())
        {
            Width = 28,
            Height = 28,
            Role = () => Radii.Control(28),
            Background = Brushes.Transparent,
            ToolTip = Tr("취소 (Esc)", "Cancel (Esc)"),
            Child = Theme.Glyph(G.Close, 14, ink.TextDim),
        };
        button.TakePointer();
        button.TakeKeyboard();
        button.MouseEnter += (_, _) => button.Background = ink.Hover;
        button.MouseLeave += (_, _) => button.Background = Brushes.Transparent;
        return button;
    }

    private Border Separator() => new() { Width = 1, Height = 20, Margin = new Thickness(6, 0, 6, 0), Background = ink.Line };

    private static Border Gap(double w) => new() { Width = w };

    private const char Microphone = '';

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool SetPropW(IntPtr hwnd, string name, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr RemovePropW(IntPtr hwnd, string name);
}
