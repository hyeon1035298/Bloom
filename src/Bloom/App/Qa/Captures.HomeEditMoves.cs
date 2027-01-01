using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    /// Three columns over a block across them all; two blocks of the middle one share a plate.
    private static readonly (string Key, int X, int W, int H)[] MovedHome =
    [
        ("notes", 0, 4, 11), ("timers", 4, 4, 5), ("threads", 4, 4, 6), ("week", 0, 8, 5),
        ("usage", 8, 4, 8), (Home.SystemKey, 8, 4, 8), (Home.CommandsKey, 0, HomeGrid.Tracks, 4),
    ];
    private const int MovedRows = 20;

    /// The one-column home's launcher.
    private const double NarrowWidth = 460;

    /// So many pictures of a movement; a pulled line goes on by so much from one to the next, in dip.
    private const int MovePictures = 6;
    private const double PulledOn = 24;

    /// 홈 편집 step by step over MovedHome: at rest, over a gap and a crossing, a gap and an edge being pulled, and a block
    /// held over each kind of place. Then a gap on its way and a block let go of, frame by frame.
    private static async Task HomeEditMoves(Launcher w, string dir, string name, Action<string, bool> check)
    {
        double wide = w.Width, high = w.Height;
        (w.Width, w.Height) = (1184, 930);
        SetHome([]);
        Settings.Current.Home =
        [
            .. MovedHome.Select(b => new HomeWidget { Key = b.Key, X = b.X, W = b.W, H = b.H, Apart = true, Group = b.Key is "timers" or "threads" ? "pair" : null }),
            .. Home.Kinds.Where(k => MovedHome.All(b => b.Key != k.key)).Select(k => new HomeWidget { Key = k.key, On = false }),
        ];
        Settings.Current.HomeRoom = MovedRows;
        w.Go(Mode.Root, "");
        w.Refresh(true);
        await Task.Delay(300);
        await Snap(w, dir, name + "-00-finished");
        w.ToggleHomeEdit();
        await Task.Delay(400);
        var grid = w.HomeForQa;
        var before = HomeState.Now();
        async Task Shot(string what)
        {
            await Task.Delay(300);
            await Snap(w, dir, $"{name}-{what}");
        }
        async Task Held(string what, string key)
        {
            check($"{name}-{what}: another place is shown and not written yet", before.Same(HomeState.Now())
                && !grid.PreviewBox(key).IsEmpty && grid.PreviewBox(key) != grid.Sheet!.Box(key));
            await Shot(what);
            w.CancelEditForQa();
            await Task.Delay(300);
        }
        // the middle of the gap at a corner of a block, in dip from the first block
        Point Corner(string key, double x, double y)
        {
            var box = grid.Sheet!.Box(key);
            box.Inflate(HomeGrid.Gap / 2, HomeGrid.Gap / 2);
            return new Point(box.Left + box.Width * x, box.Top + box.Height * y) - grid.Sheet.Origin;
        }

        await Shot("01-rest");
        w.PointForQa(Corner("notes", 1, .25));
        await Shot("02-gap");
        w.PointForQa(Corner("notes", 1, 1));
        await Shot("03-crossing");
        w.PointForQa(null);
        check(name + ": a gap is pulled", w.PullForQa(Corner("notes", 1, .25), new Vector(1.5 * grid.Sheet!.Fit.Track, 0), drop: false));
        await Held("04-gap-pulled", "notes");
        check(name + ": a crossing is pulled", w.PullForQa(Corner("notes", 1, 1), new Vector(-grid.Sheet!.Fit.Track, -2 * HomeGrid.Module), drop: false));
        await Held("05-crossing-pulled", "notes");
        w.ChooseForQa("week");
        await Shot("06-chosen");
        check(name + ": its own edge is pulled", w.PullEdgeForQa(.5, 1, new Vector(0, 2 * HomeGrid.Module), drop: false));
        await Held("07-edge-pulled", "week");
        w.ChooseForQa(null);

        w.HoldByForQa("notes", "usage", at: Middle("usage", .5, .12));
        await Held("08-held", "notes");
        w.HoldByForQa("notes", "usage", ctrl: true, centre: true);
        await Held("09-held-ctrl", "notes");
        w.HoldByForQa("week", "usage", centre: true);
        await Shot("10-stack");
        check(name + ": over the middle of another it is stacked", w.OverForQa == "usage");
        w.CancelEditForQa();
        w.HoldByForQa(Home.SystemKey, "timers", at: Middle("timers", .03, .8));
        await Held("11-beside-a-plate", Home.SystemKey);
        w.HoldForQa("notes", card: false, 1.12, .3);
        await Task.Delay(400);
        check(name + ": it is out of the launcher", w.ThrownForQa is not null);
        SaveWithThrown(w, System.IO.Path.Combine(dir, name + "-12-outside.png"));
        w.CancelEditForQa();
        w.FoldDrawerForQa(false);
        await Task.Delay(400);
        w.HoldByForQa("clock", Home.SystemKey, card: true, at: Middle(Home.SystemKey, .5, .12));
        await Held("13-from-the-drawer", "clock");
        w.FoldDrawerForQa(true);
        await Task.Delay(400);

        // A picture takes longer than the longest step of a movement (Motion.LongestStep): each shows it that much further on.
        async Task Frame(string what)
        {
            await w.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Input);
            w.Capture(System.IO.Path.Combine(dir, $"{name}-{what}.png"));
        }
        var line = Corner("notes", 1, 1);
        for (int i = 1; i <= MovePictures; i++)
        {
            w.PullForQa(line, new Vector(-PulledOn, -PulledOn) * i, drop: false);
            await Frame($"16-pull-{i}");
        }
        w.CancelEditForQa();
        await Task.Delay(400);
        w.HoldByForQa("notes", "usage", at: Middle("usage", .5, .12));
        await Task.Delay(400);
        w.DropForQa();
        for (int i = 1; i <= MovePictures; i++) await Frame($"17-let-go-{i}");
        await Task.Delay(400);
        w.UndoForQa();
        for (int i = 1; i <= MovePictures; i++) await Frame($"18-undo-{i}");
        w.ChooseForQa(null);
        await Task.Delay(400);

        w.Width = NarrowWidth;
        await Task.Delay(400);
        w.ChooseForQa("timers");
        await Shot("14-one-column");
        w.ChooseForQa(null);
        w.HoldByForQa("notes", "threads", at: Middle("threads", .5, .9));
        await Held("15-one-column-held", "notes");
        check(name + ": nothing was changed", before.Same(HomeState.Now()));
        w.ToggleHomeEdit();
        (w.Width, w.Height) = (wide, high);

        Point Middle(string key, double x, double y)
        {
            var box = grid.Sheet!.Box(key);
            return new Point(box.Left + box.Width * x, box.Top + box.Height * y);
        }
    }
}
