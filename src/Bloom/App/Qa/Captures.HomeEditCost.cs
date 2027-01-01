using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set homeedit-cost`: what 홈 편집 costs, and one picture of the home it was measured on. The home as the data folder's settings.json lays
/// it out, put into 홈 편집 and out of it EditRounds times: the time from the call to its return, to the first frame laid
/// out and to the dispatcher at rest, and what the process holds before the first and after each of them. Then what a hand does
/// there, as fast as one does it (HomeFrames): each gap and crossing pulled to and fro, a block carried over all the others, let
/// go in a swing, taken back on its way, and a pull dropped and taken up again. In homeedit-cost.txt.
internal static partial class Captures
{
    private const int EditRounds = 12;

    /// A gap is pulled so many dip a second, so far to both sides, for so many seconds.
    private const double PullPace = 600, PullWay = 90, PullSeconds = 1.8;

    /// A block is carried so many dip a second, and stays over each place for so long. In a swing it is let go after so long, and
    /// what follows is watched for so long.
    private const double CarryPace = 900, StayMs = 180, SwingMs = 500, RestMs = 700;

    /// A pull is dropped after so long; what is on its way is caught or taken back so long after it set off.
    private const double EscMs = 500, UndoneAfterMs = 90;

    private static async Task HomeEditCost(Host host, Launcher w, string dir)
    {
        var log = new StringBuilder();
        for (int i = 0; i < 60 && !host.Apps.Ready; i++) await Task.Delay(100);
        w.Width = Settings.Current.Width;
        w.Height = Settings.Current.Height;
        Theme.Apply("dark");
        w.Go(Mode.Root, "");
        await Task.Delay(1500);
        await Snap(w, dir, "homeedit-cost");
        long before = Held();
        List<double> call = [], frame = [], rest = [];
        for (int round = 1; round <= EditRounds; round++)
        {
            var clock = Stopwatch.StartNew();
            w.ToggleHomeEdit();
            call.Add(clock.Elapsed.TotalMilliseconds);
            await w.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);
            frame.Add(clock.Elapsed.TotalMilliseconds);
            await w.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.SystemIdle);
            rest.Add(clock.Elapsed.TotalMilliseconds);
            await Task.Delay(1200);
            long open = Held();
            w.ToggleHomeEdit();
            await Task.Delay(700);
            log.AppendLine(string.Create(CultureInfo.InvariantCulture, $"round {round}: call {call[^1]:0.0} ms, frame {frame[^1]:0.0} ms, rest {rest[^1]:0.0} ms, private {before} -> {open} MB edited -> {Held()} MB ended"));
        }
        log.AppendLine(string.Create(CultureInfo.InvariantCulture, $"median of rounds 2 to {EditRounds}: call {Middle(call):0.0} ms, frame {Middle(frame):0.0} ms, rest {Middle(rest):0.0} ms"));
        w.ToggleHomeEdit();
        await Task.Delay(1200);
        if (w.HomeForQa.Sheet?.Seen is { } home)
        {
            foreach (string key in home.Boxes.Keys)
            {
                double[] times = [.. Enumerable.Range(1, EditRounds * 2).Select(by => w.MakeForQa(key, by)).Skip(EditRounds).Order()];
                log.AppendLine(string.Create(CultureInfo.InvariantCulture, $"contents of {key}: median {times[times.Length / 2]:0.0} ms, most {times[^1]:0.0} ms"));
            }
            w.Refresh(true);
            await Task.Delay(600);
            await HandCost(w, home, log);
        }
        w.ToggleHomeEdit();
        await File.WriteAllTextAsync(Path.Combine(dir, "homeedit-cost.txt"), log.ToString());
    }

    private static double Middle(List<double> of) => of.Skip(1).Order().ElementAt((of.Count - 1) / 2); // the first one is the JIT's

    private static async Task HandCost(Launcher w, HomePlan home, StringBuilder log)
    {
        var seams = HomePlanLines.Seams(home);
        Point last = default; // where the hand stays once it holds nothing
        async Task Told(string what, Func<double, Point?> hand)
        {
            log.AppendLine($"{what}: {await new HomeFrames(w).Of(hand)}");
            w.CancelEditForQa();
            await Task.Delay(600);
        }
        Point Dip(double x, double y) => new Point(x * home.Fit.Track, y) - new Vector(HomeGrid.Gap, HomeGrid.Gap) / 2;
        // From the middle to one side, to the other and back.
        static double ToAndFro(double ms) => (ms / 1000 * PullPace + PullWay) % (4 * PullWay) is var way && way < 2 * PullWay ? way - PullWay : 3 * PullWay - way;

        foreach (var seam in seams)
        {
            var at = Dip((seam.Line.Left + seam.Line.Right) / 2, (seam.Line.Top + seam.Line.Bottom) / 2);
            await Told($"{string.Join(' ', seam.Before)} {(seam.Upright ? "|" : "/")} {string.Join(' ', seam.After)}", ms => Pulled(ms, at, seam.Upright ? new Vector(1, 0) : new Vector(0, 1)));
        }
        var crossings = HomePlanLines.Crossings(seams).ConvertAll(c => Dip(c.At.X, c.At.Y));
        foreach (var at in crossings) await Told($"crossing at {at.X:0}, {at.Y:0}", ms => Pulled(ms, at, new Vector(1, 1)));

        Point? Pulled(double ms, Point at, Vector way) =>
            ms <= PullSeconds * 1000 && w.PullForQa(at, way * ToAndFro(ms), drop: false) ? last = at + way * ToAndFro(ms) : null;

        // The first block is carried round over all the others.
        string held = home.Boxes.Keys.First();
        Point[] stops = [.. home.Faces.Where(f => f.Key != held).SelectMany(f => new[] { new Point(f.Value.Left + f.Value.Width * .5, f.Value.Top + 24), new Point(f.Value.Left + 24, f.Value.Top + f.Value.Height * .7) })];
        var way = new HandWay(stops, CarryPace, StayMs);
        Point? Carried(double ms)
        {
            last = way.At(ms) + w.HomeForQa.Sheet!.Origin;
            w.CarryForQa(last);
            return last;
        }
        void Take() => w.HoldByForQa(held, stops.Length > 0 ? home.Boxes.Keys.ElementAt(1) : held);

        Take();
        await Told($"{held} carried through the home", ms => ms > way.Ms ? null : Carried(ms));
        // It is let go while the hand still moves, and that is taken back when it is on its way. The first time the code for it is
        // compiled too, but for what a release brings compiled.
        foreach (var (undone, when) in new[] { (false, "for the first time"), (true, "for the first time"), (false, "again"), (true, "again") })
        {
            Take();
            double let = 0, back = 0;
            await Told($"let go in a swing{(undone ? " and undone on its way" : "")} {when}", ms =>
            {
                if (ms < SwingMs) return Carried(ms);
                if (let == 0)
                {
                    let = ms;
                    w.DropForQa();
                }
                else if (undone && back == 0 && ms > let + UndoneAfterMs)
                {
                    back = ms;
                    w.UndoForQa();
                }
                return ms > let + RestMs ? null : last;
            });
            if (!undone) w.UndoForQa();
            await Task.Delay(600);
        }
        if (seams.Count == 0) return;
        // A line that is dropped by Esc, taken again on its way back and let go.
        var first = seams.Find(s => s.Upright) ?? seams[0];
        var on = Dip((first.Line.Left + first.Line.Right) / 2, (first.Line.Top + first.Line.Bottom) / 2);
        var along = first.Upright ? new Vector(1, 0) : new Vector(0, 1);
        bool dropped = false, kept = false;
        await Told("Esc in a pull, and taken again on the way back", ms =>
        {
            if (ms < EscMs) return Pulled(ms, on, along);
            if (!dropped)
            {
                dropped = true;
                w.CancelEditForQa();
                return last;
            }
            if (ms < EscMs + UndoneAfterMs) return last;
            if (ms < 2 * EscMs) return Pulled(ms - EscMs, on, along);
            if (!kept)
            {
                kept = true;
                w.PullForQa(on, along * ToAndFro(EscMs));
            }
            return ms > 2 * EscMs + RestMs ? null : last;
        });
        w.UndoForQa();
        await Task.Delay(600);
    }

    /// The way of a hand from stop to stop, `pace` dip a second, with a rest of `stay` ms at each.
    private sealed class HandWay(Point[] stops, double pace, double stay)
    {
        public double Ms { get; } = stops.Zip(stops.Skip(1), (a, b) => (b - a).Length / pace * 1000 + stay).Sum();

        public Point At(double ms)
        {
            for (int i = 1; i < stops.Length; i++)
            {
                var way = stops[i] - stops[i - 1];
                double takes = way.Length / pace * 1000;
                if (ms < takes + stay) return stops[i - 1] + way * Math.Min(1, ms / takes);
                ms -= takes + stay;
            }
            return stops.Length > 0 ? stops[^1] : default;
        }
    }
}
