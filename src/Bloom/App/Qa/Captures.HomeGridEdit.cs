using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    /// These drags need two separate blocks and the usage menu. A fresh home has neither list.
    private static HomeState EditableSample(HomeState input)
    {
        bool Ready(string key) => input.Blocks.Exists(b => b.Identity == key && b.On && !b.Collapsed && b.In is null);
        if (Ready("notes") && Ready("t3projects") && Ready("usage")) return input;
        SetHome([("notes", 0, 0), ("usage", 0, 0), ("t3projects", 1, 0), ("timers", 1, 0)]);
        return HomeState.Now();
    }

    /// A hand on a filled page. Use the launcher's own editing paths, without taking the real pointer or keyboard.
    private static Task HomeGridEditScreens(Host host, Launcher w, string dir)
    {
        var input = Settings.Current.PreviousHome?.State() ?? HomeState.Now();
        return OnMadeUpHome(host, w, dir, "homegrid-edit", async (_, check) =>
        {
            Notices.TurnsForQa(SampleTasks(host, w));
            var sample = EditableSample(input);
            var style = Settings.Current.UiStyle;
            var usage = Settings.Current.UsageShape;
            UsageStates().First(x => x.Item1.EndsWith("-5", StringComparison.Ordinal)).Item2();
            Settings.Current.UsageShape = usage;
            foreach (string theme in new[] { "dark", "light" })
            {
                Theme.Apply(theme);
                await HomeEditMoves(w, dir, "moves-" + theme, check);
            }
            foreach (string look in UiStyle.Keys)
                foreach (string theme in new[] { "dark", "light" })
                {
                    Settings.Current.UiStyle = look;
                    UiStyle.RaiseChanged();
                    Theme.Apply(theme);
                    sample.PutBack();
                    w.Go(Mode.Root, "");
                    w.Refresh(true);
                    w.ToggleHomeEdit();
                    await Task.Delay(250);
                    string name = look + "-" + theme;
                    async Task Shot(string what)
                    {
                        await Task.Delay(220);
                        await Snap(w, dir, name + "-" + what);
                    }

                    const string key = "notes";
                    var was = HomeState.Now();
                    w.ChooseForQa("usage");
                    w.EditForQa(Key.Enter);
                    await Shot("menu");
                    var menu = w.BlockMenuForQa;
                    int index = menu?.Choices.Index ?? -1;
                    menu?.Choices.Step(1);
                    check(name + ": arrows move logical focus within the visible menu", index == 0 && menu is { IsVisible: true, Choices.Index: 1 });
                    w.CancelEditForQa();
                    check(name + ": closing leaves the home alone", w.BlockMenuForQa is null && was.Same(HomeState.Now()));
                    w.ChooseForQa(key);
                    await Shot("selected");
                    var grid = w.HomeForQa;
                    var sheet = grid.Sheet!;
                    check(name + ": blocks are editable", w.ChosenForQa?.Key == key && sheet.Active[key] is not null);
                    w.PullEdgeForQa(1, .5, new Vector(sheet.Fit.Track, 0), drop: false);
                    await Shot("line");
                    check(name + ": the line and the neighbours move", grid.PreviewBox(key).Width > sheet.Box(key).Width);
                    w.CancelEditForQa();
                    check(name + ": cancelling a pull changes nothing", was.Same(HomeState.Now()) && grid.PreviewBox(key) == sheet.Box(key));

                    w.HoldByForQa(key, "t3projects");
                    await Shot("held");
                    var slot = grid.PreviewBox(key);
                    check(name + ": a new place is offered before writing", !slot.IsEmpty && slot != sheet.Box(key) && was.Same(HomeState.Now()));
                    w.DropForQa();
                    await Shot("dropped");
                    var changed = HomeState.Now();
                    check(name + ": the picture and the drop agree", !changed.Same(was) && grid.Sheet!.Box(key) == slot);
                    w.UndoForQa();
                    check(name + ": undo restores all fields", was.Same(HomeState.Now()));
                    w.RedoForQa();
                    check(name + ": redo restores the drop", changed.Same(HomeState.Now()));
                    w.UndoForQa();
                    w.HoldByForQa(key, "t3projects");
                    w.CancelEditForQa();
                    check(name + ": cancelling a drag restores the page", was.Same(HomeState.Now()));
                    w.ChooseForQa(key);
                    w.EditForQa(Key.Right, shift: true);
                    check(name + ": Shift with an arrow moves an edge", !HomeState.Now().Same(was));
                    w.UndoForQa();
                    w.EditForQa(Key.Delete);
                    check(name + ": Delete takes off one block", !Home.Of(key)!.On);
                    w.UndoForQa();
                    check(name + ": undo of Delete restores the page", was.Same(HomeState.Now()));
                    w.ToggleHomeEdit();
                }
            Settings.Current.UiStyle = style;
            UiStyle.RaiseChanged();
            Notices.TurnsForQa();
        });
    }
}
