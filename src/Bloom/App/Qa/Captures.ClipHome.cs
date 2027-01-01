using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Bloom.Core;
using Bloom.Music;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    /// Room beside the launcher for 홈 편집's panel and the gap to it.
    private const double PanelRoom = 384;

    /// The home with only these on it, `rows` modules high.
    private static void SetClipHome(int rows, params (string Key, int X, int W, int H)[] blocks)
    {
        SetHome([]);
        Settings.Current.Home =
        [
            .. blocks.Select(b => new HomeWidget { Key = b.Key, X = b.X, W = b.W, H = b.H, Apart = true }),
            .. Home.Kinds.Where(k => blocks.All(b => b.Key != k.key)).Select(k => new HomeWidget { Key = k.key, On = false }),
        ];
        Settings.Current.HomeRoom = rows;
    }

    private static string ClipPlaces(Launcher w) => w.HomeForQa.Sheet is { } sheet
        ? $"{sheet.Shown.High}/{sheet.Fit.Room} {string.Join(" ", sheet.Shown.Places.Select(p => $"{p.Key}:{p.X}+{p.W}x{p.H}"))}"
        : "no home";

    /// 홈 편집 pressed: its panel comes beside the launcher, which makes room for it.
    private static async Task OpenClipPanel(ClipRecorder clip, ClipStage stage, Launcher w, Action<string, bool> check)
    {
        await clip.Go(Called(w, Tr("홈 편집", "Edit Home")), 0.6);
        await clip.Press();
        var panel = w.HomePanelForQa;
        check("the panel is out", panel is not null);
        var frame = panel!.FrameForQa;
        stage.Put(frame, new Point(stage.Size.Width - ClipEdge - frame.ActualWidth, ClipEdge), () => Radii.Small, 0);
        await clip.Slide(w.FrameForQa, new Point(ClipEdge, ClipEdge), frame);
    }

    /// 완료 pressed in the panel: it goes, and the launcher goes back to the middle.
    private static async Task CloseClipPanel(ClipRecorder clip, ClipStage stage, Launcher w)
    {
        var frame = w.HomePanelForQa!.FrameForQa;
        await clip.Go(Called(frame, Tr("완료", "Done")), 0.6);
        await clip.Press(() => stage.Take(frame));
        await clip.Slide(w.FrameForQa, new Point(ClipEdge + PanelRoom / 2, ClipEdge));
    }

    /// clip-home: 홈 편집. A gap between two blocks is pulled, a block goes to another place, one comes in from the panel.
    private static Task HomeClip(Host host, Launcher w, string dir) => OnMadeUpHome(host, w, dir, "clip-home", async (_, check) =>
    {
        ClipNotes();
        Settings.Current.HomeSidebarHidden = true;
        Launcher.PanelForQa = true;
        using var stage = LauncherStage(w, 920, 664, PanelRoom);
        Theme.Apply("dark");
        SetClipHome(15, ("usage", 0, 12, 4), ("notes", 0, 4, 6), ("timers", 4, 4, 6), (Home.SystemKey, 8, 4, 6));
        w.Go(Mode.Root, "");
        w.Refresh(true);
        await Task.Delay(600);
        check("it begins as " + ClipPlaces(w), true);
        using var clip = Film(stage, dir, "home");
        await clip.Go(new Point(stage.Size.Width * .6, stage.Size.Height * .86), 0.04);
        await clip.Hold(0.6);
        await OpenClipPanel(clip, stage, w, check);
        await clip.Hold(0.5);
        var grid = w.HomeForQa;
        Point Onto(Point fromFirst) => stage.Of(grid, fromFirst + grid.Sheet!.Origin);

        // both sides of a gap
        var box = grid.Sheet!.Box("notes");
        var line = new Point(box.Right + HomeGrid.Gap / 2, box.Top + box.Height * .6) - grid.Sheet.Origin;
        var at = Onto(line);
        await clip.Go(at, 0.6);
        w.PointForQa(line);
        await clip.Hold(0.25);
        await clip.Grab(() => check("a gap is pulled", w.PullForQa(line, default, drop: false)));
        await clip.Go(at + new Vector(1.6 * grid.Sheet!.Fit.Track, 0), 0.8, p => w.PullForQa(line, p - at, drop: false));
        await clip.Hold(0.2);
        w.PullForQa(line, clip.Pointer!.Value - at);
        await clip.Hold(0.5);
        check("pulled: " + ClipPlaces(w), true);

        // a block to another place, quickly: one that comes slowly over the notes is meant to go above them
        await Carry(grid, grid.Sheet!.Box(Home.SystemKey).TopLeft + new Vector(70, 16), Home.SystemKey, false, notes => new Point(notes.Left + 24, notes.Top + notes.Height / 2), 0.6);
        check("carried: " + ClipPlaces(w), true);

        // one more from the panel
        await clip.Go(Called(w.HomePanelForQa!.FrameForQa, Tr("블록 추가", "Add blocks")), 0.5);
        await clip.Press();
        await ClipRecorder.Until(() => w.DrawerForQa is not null && w.PicturesDoneForQa);
        await clip.Hold(0.4);
        var tile = w.DrawerForQa!.Row.Tiles.First(t => t.Id == "tokenchart");
        await Carry(tile, new Point(tile.ActualWidth * .5, tile.ActualHeight * .4), "tokenchart", true, notes => new Point(grid.ActualWidth / 2, notes.Bottom + 60), 0.9);
        check("put in: " + ClipPlaces(w), grid.Sheet!.Shown.Places.Any(p => p.Key == "tokenchart"));

        await CloseClipPanel(clip, stage, w);
        await clip.Hold(1.3);
        await Finish(clip, check);

        // `to`: where, by where the notes are
        async Task Carry(FrameworkElement from, Point grab, string key, bool card, Func<Rect, Point> to, double seconds)
        {
            await clip.Go(stage.Of(from, grab), 0.5);
            var press = stage.In(grid, clip.Pointer!.Value);
            await clip.Grab(() => w.HoldByForQa(key, "usage", card, at: press));
            await clip.Go(stage.Of(grid, to(grid.Sheet!.Box("notes"))), seconds, p => w.CarryForQa(stage.In(grid, p)));
            await clip.Hold(0.5);
            w.DropForQa();
            await clip.Hold(0.6);
        }
    });

    /// clip-homes: 완성된 홈 in 홈 편집's panel. Each is seen on the home as it is pointed at, and one is taken.
    private static Task HomesClip(Host host, Launcher w, string dir) => OnMadeUpHome(host, w, dir, "clip-homes", async (_, check) =>
    {
        Notices.TurnsForQa(SampleTasks(host, w));
        ClipNotes();
        Settings.Current.HomeSidebarHidden = true;
        Launcher.PanelForQa = true;
        using var stage = LauncherStage(w, 920, 700, PanelRoom);
        Theme.Apply("dark");
        SetClipHome(16, ("usage", 0, 12, 4), ("notes", 0, 6, 6), ("timers", 6, 6, 6), ("week", 0, 12, 6));
        w.Go(Mode.Root, "");
        w.Refresh(true);
        await Task.Delay(600);
        using var clip = Film(stage, dir, "homes");
        await clip.Go(new Point(stage.Size.Width * .6, stage.Size.Height * .8), 0.04);
        await clip.Hold(0.5);
        await OpenClipPanel(clip, stage, w, check);
        await clip.Hold(0.2);
        var panel = w.HomePanelForQa!.FrameForQa;
        await clip.Go(Called(panel, Tr("블록 추가", "Add blocks")), 0.4);
        await clip.Press();
        await ClipRecorder.Until(() => w.DrawerForQa is not null);
        await clip.Hold(0.15);
        await clip.Go(Called(panel, Tr("완성된 홈", "Ready-made homes")), 0.35);
        await clip.Press();
        await ClipRecorder.Until(() => w.PicturesDoneForQa);
        await clip.Hold(0.35);
        foreach (string id in new[] { "tasks", "plans", "ai" })
        {
            var tile = w.DrawerForQa!.Row.Tiles.First(t => t.Id == id);
            await clip.Go(tile, 0.45, 0.6, 0.45);
            await clip.Hold(0.95);
            check(id + ": " + ClipPlaces(w), true);
        }
        await clip.Press();
        await clip.Hold(0.4);
        // up along the panel's edge, as each home passed on the way would be tried on
        var aside = stage.Of(panel, new Point(panel.ActualWidth - 7, 0));
        await clip.Go(new Point(aside.X, clip.Pointer!.Value.Y), 0.25);
        await clip.Go(new Point(aside.X, aside.Y + 110), 0.35);
        await CloseClipPanel(clip, stage, w);
        await clip.Hold(1.5);
        await Finish(clip, check);
        Notices.TurnsForQa();
        OtherApps.Forget();
    });
}
