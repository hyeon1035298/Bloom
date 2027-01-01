using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Bloom.Core;
using Bloom.Native;

namespace Bloom.Ui;

/// How much Bloom moves (설정 > 애니메이션). System follows Windows' animation effects, Reduced allows only fades.
/// Energy saver rests both kinds. WPF timelines go through Paced; custom moves share a clock (MotionTrack).
internal static class Motion
{
    public const int EnterMs = 220, ExitMs = 150, QuickMs = 160, CoverMs = 80;
    public const double Step = 8, PageStep = 12, Give = 1, Grow = 0.96;
    public const float Place = 22, Quick = 32, Wheel = 28; // spring pulls, per second
    internal const double LongestStep = 0.04;

    /// Ease out, fast at first and at rest at the end.
    public static double Out(double t)
    {
        double left = 1 - t;
        return 1 - left * left * left;
    }

    /// Things may slide, grow and sweep.
    public static bool Moves => Allowed(false);

    public static bool Fades => Allowed(true);

    /// Only an action from the pointer travels. Focus changes caused by the action do not change its input device.
    public static bool ByPointer => InputManager.Current.MostRecentInputDevice is MouseDevice or StylusDevice;

    // Forever animations need to hear about energy saver and Windows' animation setting even when the glass
    // doesn't change. Short moves check on each frame.
    internal static event EventHandler? Changed;
    internal static void Refresh() => Changed?.Invoke(null, EventArgs.Empty);

    private static bool Allowed(bool fade) => !SystemEffects.Saving && Settings.Current.Animation switch
    {
        "on" => true,
        "reduced" => fade,
        "off" => false,
        _ => SystemParameters.ClientAreaAnimation,
    };

    /// The frame rate picked in 설정 > 애니메이션 on this animation (0 = the screen's own).
    public static T Paced<T>(T animation) where T : Timeline
    {
        int fps = Settings.Current.AnimationFps;
        if (fps > 0 && (Timeline.GetDesiredFrameRate(animation) is not { } limit || fps < limit)) Timeline.SetDesiredFrameRate(animation, fps);
        return animation;
    }

    /// A repeating property animation needs an explicit stop. Detaching it from the property alone leaves
    /// WPF asking for frames until the clock is collected. Pass null at rest, also when the owner is hidden.
    public static void Repeat(IAnimatable target, DependencyProperty property, ref AnimationClock? active, DoubleAnimation? next)
    {
        active?.Controller!.Remove();
        if (next is not null) next.RepeatBehavior = RepeatBehavior.Forever;
        active = next is null ? null : Paced(next).CreateClock();
        target.ApplyAnimationClock(property, active);
    }

    // One clock per dispatcher. A Rendering subscription would itself put software drawing into WPF's
    // presentation interlock, even when the display signal is already pacing our frames.
    private static readonly TimeSpan Beat = TimeSpan.FromDays(1);
    [ThreadStatic] private static AnimationClock? clock;
    [ThreadStatic] private static FramePulse? pulse;
    [ThreadStatic] private static Action<double>? ticks;
    [ThreadStatic] private static TimeSpan last;
    [ThreadStatic] private static double time;

    /// Seconds on the shared frame clock. It stands still between movements.
    internal static double Time => time;
    internal static bool OnDisplayClock => pulse is not null;

    internal static void Start(Action<double> tick)
    {
        ticks += tick;
        if (clock is not null || pulse is not null) return;
        if (Settings.Current.AnimationFps == 0 && Moves && RenderOptions.ProcessRenderMode == RenderMode.SoftwareOnly
            && OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        {
            pulse = new FramePulse(Pulse);
            pulse.Next();
            return;
        }
        StartClock();
    }

    private static void Pulse(double? step)
    {
        if (ticks is not null && step is { } elapsed) Advance(elapsed);
        if (ticks is not null && step.HasValue && Settings.Current.AnimationFps == 0 && Moves) pulse!.Next();
        else
        {
            pulse!.End();
            pulse = null;
            if (ticks is not null) StartClock(); // display unavailable or settings changed
        }
    }

    private static void StartClock()
    {
        last = default;
        var beat = Paced(new DoubleAnimation(0, 1, Beat) { RepeatBehavior = RepeatBehavior.Forever });
        clock = beat.CreateClock();
        clock.CurrentTimeInvalidated += Frame;
    }

    // A replacement can follow in this same turn. A new root clock would spend its first frame at time zero.
    internal static void Stop(Action<double> tick) => ticks -= tick;

    // A throwing callback must neither prevent the next display wait nor keep a broken movement
    // subscribed forever. Enumerate the snapshot: a callback can remove or replace itself.
    private static void Advance(double elapsed)
    {
        time += Math.Min(elapsed, LongestStep);
        foreach (var tick in Delegate.EnumerateInvocationList(ticks))
        {
            try { tick(time); }
            catch (Exception e)
            {
                Stop(tick);
                Log.Error("motion tick", e);
            }
        }
    }

    // The time WPF chose for this frame, not the instant each handler happened to run. A slow layout takes only
    // one long step: the first frame after it must not skip most of a move.
    private static void Frame(object? sender, EventArgs e)
    {
        if (sender != clock || clock?.CurrentTime is not { } at) return;
        if (ticks is null)
        {
            clock.CurrentTimeInvalidated -= Frame;
            clock.Controller!.Remove();
            clock = null;
            return;
        }
        if (at == last) return;
        var step = at - last;
        if (step < TimeSpan.Zero) step += Beat;
        last = at;
        Advance(step.TotalSeconds);
    }
}
