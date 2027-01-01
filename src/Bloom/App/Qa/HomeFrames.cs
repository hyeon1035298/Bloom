using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

/// The home from one frame to the next while something is done to it by hand: how long each frame took, how long the thread was at
/// work for it, how far the plates went in it, and how much of that neither the hand nor their springs account for.
internal sealed class HomeFrames(Launcher w)
{
    /// A frame longer than this is told apart, with what held it up, in ms.
    private const double Long = 16;

    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly List<double> frames = [], work = [];
    private readonly List<string> slow = [];
    private Dictionary<string, Rect> seen = [];
    private Dictionary<string, Way> went = [];
    private double time = Motion.Time, before, step, leap;
    private string stepAt = "", leapAt = "";

    /// How far the four sides of a plate went.
    private readonly record struct Way(double Left, double Top, double Right, double Bottom)
    {
        public double Most => Math.Max(Math.Max(Math.Abs(Left), Math.Abs(Top)), Math.Max(Math.Abs(Right), Math.Abs(Bottom)));
    }

    /// `hand` is told the milliseconds since the first frame, moves the hand and tells where it is, or null when it has done all.
    public async Task<HomeFrames> Of(Func<double, Point?> hand)
    {
        var done = new TaskCompletionSource();
        TimeSpan? drawn = null;
        double first = 0, last = 0, began = 0, busy = 0, asked = 0;
        int depth = 0;
        bool inFrame = false;
        Point? before = null;
        var (jit, pause) = (JitInfo.GetCompilationTime(), GC.GetTotalPauseDuration());
        seen = Seen();
        w.Dispatcher.Hooks.OperationStarted += Began;
        w.Dispatcher.Hooks.OperationCompleted += Ended;
        CompositionTarget.Rendering += Next;
        await done.Task;
        CompositionTarget.Rendering -= Next;
        w.Dispatcher.Hooks.OperationStarted -= Began;
        w.Dispatcher.Hooks.OperationCompleted -= Ended;
        return this;

        void Began(object sender, DispatcherHookEventArgs e)
        {
            if (depth++ == 0) began = clock.Elapsed.TotalMilliseconds;
        }

        // What was done since the frame before, and this frame itself, down to its drawing.
        void Ended(object sender, DispatcherHookEventArgs e)
        {
            if (depth == 0 || --depth > 0) return;
            double now = clock.Elapsed.TotalMilliseconds;
            busy += now - began;
            if (!inFrame) return;
            inFrame = false;
            work.Add(busy);
            if (busy > Long) slow.Add(string.Create(CultureInfo.InvariantCulture,
                $"    at {last - first:0} ms: {busy:0.0} ms of work, compiling {(JitInfo.GetCompilationTime() - jit).TotalMilliseconds:0.0}, collecting {(GC.GetTotalPauseDuration() - pause).TotalMilliseconds:0.0}"));
            (busy, jit, pause) = (0, JitInfo.GetCompilationTime(), GC.GetTotalPauseDuration());
            if (Follow(asked * HomeMagnet.Faster, last - first)) asked = 0;
        }

        void Next(object? sender, EventArgs e)
        {
            if (done.Task.IsCompleted || e is not RenderingEventArgs tick || tick.RenderingTime == drawn) return;
            drawn = tick.RenderingTime;
            double now = clock.Elapsed.TotalMilliseconds;
            if (last == 0) first = now;
            else
            {
                frames.Add(now - last);
                if (now - last > Long) slow.Add(string.Create(CultureInfo.InvariantCulture, $"    at {now - first:0} ms: {now - last:0.0} ms after the frame before"));
            }
            last = now;
            if (hand(now - first) is not { } p)
            {
                done.TrySetResult();
                return;
            }
            // A line does not move before the hand has gone the way of a drag; that way counts until it does.
            if (before is { } b) asked += Math.Max(Math.Abs(p.X - b.X), Math.Abs(p.Y - b.Y));
            (before, inFrame) = (p, true);
        }
    }

    private Dictionary<string, Rect> Seen() => w.HomeForQa.Children.OfType<FrameworkElement>().Select(c => (string)c.Tag)
        .Where(key => w.HomeForQa.SeenAt(key) is not null).ToDictionary(key => key, key => w.HomeForQa.SeenAt(key)!.Value);

    /// How far each plate went in this frame beyond the `asked` dip of the hand. A spring goes on as fast as it was, and
    /// turns no sooner than its pull makes it; a plate that was let go of is as fast as a hand can be. What is more than that is a leap.
    /// False: nothing moved, or the springs have not gone on since the last time.
    private bool Follow(double asked, double at)
    {
        if (Motion.Time == time) return false;
        double ms = (Motion.Time - time) * 1000; // the time the springs go by
        time = Motion.Time;
        var now = Seen();
        var next = new Dictionary<string, Way>();
        foreach (var (key, box) in now)
        {
            if (!seen.TryGetValue(key, out var was)) continue;
            var way = next[key] = Between(was, box);
            if (way.Most - asked > step) (step, stepAt) = (way.Most - asked, Told(key));
            double speed = went.TryGetValue(key, out var last) ? last.Most / Math.Max(1, before) : Launcher.SpeedMost / 1000;
            double left = w.HomeForQa.PreviewBox(key) is { IsEmpty: false } place ? Between(was, place).Most : was.Height;
            // From the middle of the frame before to the middle of this one the spring pulled at it.
            double more = way.Most - asked - speed * ms - Motion.Quick * Motion.Quick * left * ms * (ms + before) / 2e6;
            if (more > leap) (leap, leapAt) = (more, Told(key));
        }
        (seen, went, before) = (now, next, ms);
        return next.Values.Any(way => way.Most > 0);

        static Way Between(Rect a, Rect b) => new(b.Left - a.Left, b.Top - a.Top, b.Right - a.Right, b.Bottom - a.Bottom);
        string Told(string key) => string.Create(CultureInfo.InvariantCulture, $"{key} at {at:0} ms in {ms:0.0} ms");
    }

    public override string ToString()
    {
        if (frames.Count < 10) return "no frames";
        string text = string.Create(CultureInfo.InvariantCulture,
            $"{frames.Count} frames, {Times(frames)}, work {Times(work)}, greatest step {step:0.0} dip ({stepAt}), greatest leap {leap:0.0} dip ({leapAt})");
        return slow.Count == 0 ? text : string.Join('\n', [text, .. slow]);
    }

    private static string Times(List<double> times) => string.Create(CultureInfo.InvariantCulture,
        $"median {At(times, .5):0.0} ms, 95 % {At(times, .95):0.0} ms, most {times.Max():0.0} ms");

    private static double At(List<double> times, double part) => times.Order().ElementAt((int)(times.Count * part));
}
