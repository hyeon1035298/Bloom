using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set homedrawer`: 홈 편집's drawer over the home as the data folder's settings.json lays it out, in its theme and
/// style: every tab with its pictures drawn, each finished home pointed at, the drawer folded, a tile held over the home
/// and let go, a finished home taken and the one before it brought back in the next editing. How long the pictures took,
/// the drawer's size and whether the home kept stayed the user's while a finished one was pointed at are in homedrawer.txt.
internal static partial class Captures
{
    private static async Task HomeDrawerScreens(Host host, Launcher w, string dir)
    {
        var log = new StringBuilder();
        for (int i = 0; i < 60 && !host.Apps.Ready; i++) await Task.Delay(100);
        w.Width = Settings.Current.Width;
        w.Height = Settings.Current.Height;
        Theme.Apply(Settings.Current.Theme);
        w.Go(Mode.Root, "");
        await Task.Delay(900);
        w.ToggleHomeEdit();
        w.FoldDrawerForQa(false);
        await Pictures("all");
        await Snap(w, dir, "drawer-all");
        foreach (string tab in new[] { nameof(HomeTab.Ai), nameof(HomeTab.Plans), nameof(HomeTab.Files), nameof(HomeTab.System), nameof(HomeTab.Tools), nameof(HomeTab.Lab) })
        {
            w.DrawerTabForQa(tab);
            await Pictures(tab);
            await Snap(w, dir, "drawer-" + tab.ToLowerInvariant());
        }
        w.DrawerTabForQa("homes");
        await Pictures("homes");
        await Snap(w, dir, "drawer-homes");
        string was = Home.Arrangement();
        foreach (string id in FinishedHome.All.Select(h => h.Id))
        {
            w.PointHomeForQa(id);
            await Task.Delay(300);
            await Snap(w, dir, "drawer-homes-" + id);
            log.AppendLine($"{id} pointed at: kept {(Home.Arrangement() == was ? "the user's" : "CHANGED")}");
        }
        w.PointHomeForQa(null);
        await Task.Delay(300);
        log.AppendLine($"left: {(Home.Arrangement() == was ? "the user's" : "CHANGED")}");
        await Snap(w, dir, "drawer-homes-left");
        w.DrawerTabForQa("all");
        await Pictures("all again");
        if (Home.Offered() is [_, var held, ..] && w.HomeForQa.Sheet?.Shown.Places is [var first, ..])
        {
            w.ScrollForQa(0);
            w.HoldByForQa(held, first.Key, card: true);
            await Snap(w, dir, "drawer-held");
            w.DropForQa();
            await Task.Delay(600);
            await Snap(w, dir, "drawer-dropped");
        }
        w.FoldDrawerForQa(true);
        await Snap(w, dir, "drawer-folded");
        was = Home.Arrangement();
        w.PickHomeForQa("tasks");
        w.ToggleHomeEdit();
        await Task.Delay(300);
        log.AppendLine($"ended: drawer {(w.DrawerForQa is null ? "gone" : "STILL THERE")}");
        w.ToggleHomeEdit();
        w.DrawerTabForQa("homes");
        await Pictures("with the home left");
        await Snap(w, dir, "drawer-previous");
        w.PointHomeForQa(FinishedHome.Previous);
        await Task.Delay(300);
        await Snap(w, dir, "drawer-previous-pointed");
        w.PickHomeForQa(FinishedHome.Previous);
        await Task.Delay(300);
        await Snap(w, dir, "drawer-previous-back");
        log.AppendLine($"brought back: {(Home.Arrangement() == was ? "the user's" : "ANOTHER")}");
        w.ToggleHomeEdit();
        await Task.Delay(300);
        await File.WriteAllTextAsync(Path.Combine(dir, "homedrawer.txt"), log.ToString());

        async Task Pictures(string what)
        {
            var clock = Stopwatch.StartNew();
            await Task.Delay(50);
            while (!w.PicturesDoneForQa && clock.ElapsedMilliseconds < 10_000) await Task.Delay(20);
            log.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{what}: pictures {(w.PicturesDoneForQa ? "there" : "MISSING")} after {clock.ElapsedMilliseconds} ms, {w.DrawerForQa!.Row.Tiles.Count} tiles, {w.DrawerForQa.Row.InSight.Count()} in sight, drawer {w.DrawerForQa.ActualWidth:0}x{w.DrawerForQa.ActualHeight:0}"));
        }
    }
}
