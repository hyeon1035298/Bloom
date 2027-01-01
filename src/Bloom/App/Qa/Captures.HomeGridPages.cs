using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Threading.Tasks;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    private static Task HomeGridPagesScreens(Host host, Launcher w, string dir)
    {
        var initial = HomeState.Now();
        var book = HomeBook.Kept;
        return OnMadeUpHome(host, w, dir, "homegrid-pages", async (_, check) =>
        {
            var style = Settings.Current.UiStyle;
            Notices.TurnsForQa(SampleTasks(host, w));
            var sample = EditableSample(initial);
            foreach (string look in UiStyle.Keys)
                foreach (string theme in new[] { "dark", "light" })
                {
                    Settings.Current.UiStyle = look;
                    UiStyle.RaiseChanged();
                    Theme.Apply(theme);
                    HomeBook.Restore(book);
                    sample.PutBack();
                    w.Go(Mode.Root, "");
                    w.Refresh(true);
                    w.ToggleHomeEdit();
                    await Task.Delay(220);
                    string name = look + "-" + theme;
                    async Task Shot(string what)
                    {
                        await Task.Delay(250);
                        await Snap(w, dir, name + "-" + what);
                    }

                    const string over = "notes", under = "t3projects";
                    var first = HomeState.Now();
                    var grid = w.HomeForQa;
                    w.HoldByForQa(over, under, centre: true);
                    await Task.Delay(620);
                    await Shot("over");
                    check(name + ": waiting changes no field", first.Same(HomeState.Now()));
                    var slot = grid.PreviewBox(under);
                    w.DropForQa();
                    w.ChooseForQa(null);
                    await Shot("stack");
                    var here = grid.Sheet!.Box(over);
                    check(name + ": one place", !here.IsEmpty && here == slot && grid.Sheet.Box(under).IsEmpty && HomeLayers.Of(over).Count == 2);
                    w.TurnLayer(under);
                    w.ChooseForQa(null);
                    await Shot("turn");
                    check(name + ": same place after turning", grid.Sheet!.Box(under) == here && grid.Sheet.Box(over).IsEmpty);
                    w.UndoForQa();
                    check(name + ": undo turns it back", Home.Of(over)!.Shown);
                    w.UndoForQa();
                    check(name + ": undo restores both places", first.Same(HomeState.Now()));
                    w.NewPageForQa();
                    await Shot("empty");
                    check(name + ": a new empty page with the drawer open", HomeBook.At == 1 && w.DrawerForQa is { Folded: false } && !Home.Order().Any(b => b.On));
                    w.ShowPageForQa(0);
                    w.MoveToForQa(over, 1);
                    check(name + ": a move takes one block off", !Home.IsOn(over));
                    w.ShowPageForQa(1);
                    check(name + ": a move puts one block on", Home.IsOn(over) && !grid.Sheet!.Box(over).IsEmpty);
                    w.UndoForQa();
                    check(name + ": undo restores the first and clears the second", HomeBook.At == 0 && first.Same(HomeState.Now())
                        && !HomeBook.Copy(1).Blocks.Exists(b => b.On));
                    w.RedoForQa();
                    w.ShowPageForQa(1);
                    w.PickHomeForQa("plans");
                    w.ToggleHomeEdit();
                    await Shot("pages");
                    w.ShowPageForQa(0);
                    check(name + ": the first still has its own layout", !Home.IsOn(over) && HomeBook.Count == 2);

                    var sw = new SettingsWindow(host) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false };
                    try
                    {
                        sw.Show();
                        sw.Page("launcher");
                        sw.GroupForQa(Tr("홈 블록", "Home Blocks"));
                        for (int i = 0; i < 40 && !sw.ViewForQa.HomePictureDoneForQa; i++) await Task.Delay(50);
                        await Task.Delay(240);
                        await SaveSettings(sw, Path.Combine(dir, name + "-settings.png"));
                    }
                    finally { sw.Close(); }
                }
            HomeBook.Restore(book);
            initial.PutBack();
            Notices.TurnsForQa();
            Settings.Current.UiStyle = style;
            UiStyle.RaiseChanged();
        });
    }
}
