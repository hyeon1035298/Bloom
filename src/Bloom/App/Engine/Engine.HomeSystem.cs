using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// The home's 시스템 block places system buttons beside the PC's vertical sliders. It follows the system
/// view's selection and live updates, except for controls that need a separate block.
internal sealed partial class Engine
{
    /// Those of it while the user picked none.
    private static readonly PcPart[] HomeSystemUsual = [PcPart.Volume, PcPart.Output, PcPart.Microphone, PcPart.DarkMode, PcPart.Bluetooth, PcPart.ScreenOff];

    /// The parts that a switch of the root search is too (Toggles), by whose id they are pinned and counted.
    private static string SystemId(PcPart part) => part.Key switch
    {
        "volume" => "sys:mute",
        "output" => "sys:output",
        "microphone" => "sys:mic",
        "darkMode" => "sys:dark",
        "bluetooth" => "sys:bluetooth",
        "wifi" => "sys:wifi",
        "screenOff" => "sys:display",
        var key => "sys:" + key,
    };

    internal Section SystemBlock(HomeWidget w)
    {
        void Open() => host.RunCommand("cmd:system");
        var block = new Section(Home.Name(w.Key)) { Open = Open };
        if (w.Collapsed) return block; // its header asks the PC nothing
        block.Choice = () => Section2.Link(Tr("전체", "All"), Tr("시스템 화면 열기", "Open the system view"), Open);

        var parts = Settings.Current.SystemParts is { Count: > 0 } picked ? PcPart.Shown(picked).FindAll(p => p.Shape != PcPartShape.Wide) : [.. HomeSystemUsual];
        if (parts.Count == 0) parts = [.. HomeSystemUsual];
        List<PcPart> levels = parts.FindAll(p => p.Shape == PcPartShape.Fader), pressed = parts.FindAll(p => p.Shape != PcPartShape.Fader);
        var pc = PcFor(parts);
        List<int> lines = [.. levels.Select(level => PcLevelView.Count(level, pc))];
        double column = LevelPlaces.LowColumn;
        HomeSpec Size(double wide) => SystemPlan.Size(wide, lines, pressed.Count, column);
        block.ChoiceKey = string.Join(',', lines);
        block.Size = Size;

        SystemPanel? panel = null;
        SystemPanel In(HomeSpot spot) => panel = new SystemPanel(spot, lines, pressed.Count, column);
        SystemPanel Panel() => panel ?? In(new HomeSpot(HomeColumns.ColumnMin, Size(HomeSpot.Words(HomeColumns.ColumnMin)).Usual + HomeSpot.Around(HomeHead.Small)));
        block.Lay = spot => HomeBody.Of(In(spot).Rows, panel);

        // the levels first: a place too small for all of it leaves out the last
        for (int i = 0; i < levels.Count; i++)
        {
            var (level, had) = (levels[i], lines[i]);
            block.Items.Add(SystemItem(level, pc, () => PartGround.Tile, () =>
            {
                var view = new PcLevelView(level, pc, Panel().Level);
                view.Updated += () =>
                {
                    if (PcLevelView.Count(level, pc) != had) host.Window.DataChanged(); // a monitor came or went
                };
                return view;
            }));
        }
        for (int i = 0; i < pressed.Count; i++)
        {
            var (at, part) = (i, pressed[i]);
            block.Items.Add(SystemItem(part, pc, () => Panel().Ground, () => Panel().Pressed(at, part, pc)));
        }
        return block;
    }

    private ResultItem SystemItem(PcPart part, PcState pc, Func<PartGround> ground, Func<PcView> make)
    {
        string id = SystemId(part);
        var item = PartItem(part, pc, id, ground, make);
        var run = item.Run!;
        item.Run = () =>
        {
            Usage.Touch(id);
            run();
        };
        if (Array.Find(Toggles, t => t.Id == id) is not { } toggle) return item;
        item.Kind = ItemKind.Toggle;
        item.AsFavorite = new Favorites.Entry { Id = id, Kind = "sys", Title = Tr(toggle.Ko, toggle.En) };
        return item;
    }

    /// Has the sound read before the home is opened first, so that the block comes with its level. What was read stays.
    private static void ReadSound()
    {
        var enough = TimeSpan.FromSeconds(2);
        var hold = PcState.Now.Want(PcWant.Sound, PcWant.DarkMode);
        var ui = Dispatcher.CurrentDispatcher;
        _ = Task.Delay(enough).ContinueWith(_ => ui.BeginInvoke(hold.Dispose), TaskScheduler.Default);
    }
}
