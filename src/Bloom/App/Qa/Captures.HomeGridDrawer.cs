using System;
using System.Linq;
using System.Threading.Tasks;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    private static Task HomeGridDrawerScreens(Host host, Launcher w, string dir)
    {
        var initial = HomeState.Now();
        return OnMadeUpHome(host, w, dir, "homegrid-drawer", async (_, check) =>
        {
            var style = Settings.Current.UiStyle;
            Notices.TurnsForQa(SampleTasks(host, w));
            foreach (string look in UiStyle.Keys)
                foreach (string theme in new[] { "dark", "light" })
                {
                    string name = look + "-" + theme;
                    Settings.Current.UiStyle = look;
                    UiStyle.RaiseChanged();
                    Theme.Apply(theme);
                    initial.PutBack();
                    w.Go(Mode.Root, "");
                    w.Refresh(true);
                    w.ToggleHomeEdit();
                    await Task.Delay(200);
                    var before = HomeState.Now();
                    var page = w.HomeForQa.Sheet!;
                    async Task Shot(string what)
                    {
                        await Task.Delay(220);
                        await Snap(w, dir, name + "-" + what);
                    }
                    check(name + ": editing opens without a drawer", w.DrawerForQa is { Folded: true });
                    foreach (string tab in new[] { "all", "homes" })
                    {
                        w.DrawerTabForQa(tab);
                        await Task.Delay(180);
                        for (int i = 0; i < 50 && !w.PicturesDoneForQa; i++) await Task.Delay(100);
                        check(name + ": the drawer has pictures for " + tab, w.PicturesDoneForQa);
                        await Shot(tab == "all" ? "blocks" : "homes");
                    }
                    check(name + ": drawer overlays the page", w.HomeForQa.Sheet!.Window == page.Window);
                    w.PointHomeForQa("quiet");
                    await Task.Delay(300);
                    check(name + ": a preview changes no field", before.Same(HomeState.Now()));
                    w.PointHomeForQa(null);
                    await Task.Delay(250);
                    w.FoldDrawerForQa(true);
                    foreach (var template in FinishedHome.All)
                    {
                        var width = Settings.Current.Width;
                        w.PickHomeForQa(template.Id);
                        w.ToggleHomeEdit();
                        await Shot("home-" + template.Id);
                        var shown = w.HomeForQa.Sheet!;
                        check(name + ": " + template.Id + " fits the chosen width", width == Settings.Current.Width
                            && shown.Shown.Places.Count > 0 && shown.Shown.Places.All(p => shown.Box(p.Key).Width > 0)
                            && (template.Id != "quiet" || Home.Wide == 6));
                        w.ToggleHomeEdit();
                    }
                    w.ToggleHomeEdit();
                }
            Notices.TurnsForQa();
            Settings.Current.UiStyle = style;
            UiStyle.RaiseChanged();
        });
    }
}
