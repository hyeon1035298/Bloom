using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using Bloom.Core;
using Bloom.Music;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    /// A home with a block of each kind: cards, lists, token blocks drawn as one, the favorites and start buttons.
    private static readonly (string Key, int Column, int Count)[] EditedHome =
        [("usage", 0, 0), ("clipboard", 0, 3), ("player", 0, 0), ("favorites", 0, 0), ("timers", 1, 3), ("tokens", 1, 0), ("tokenchart", 1, 0), ("tokenmodels", 1, 3), (Home.SystemKey, 2, 0), ("threads", 2, 3), ("commands", 2, 0)];

    /// `--qa-set homeedit`: a part of a joined block, a split plate, an edge meeting its neighbour,
    /// a row taken off a list and a command taken off the grid. The last frames follow a long list through a drop.
    private static Task HomeEditScreens(Host host, Launcher w, string dir) => OnMadeUpHome(host, w, dir, "homeedit", async (_, check) =>
    {
        OtherApps.SetForQa(new MediaNow("Spotify.exe", Tr("새벽 산책", "Morning Walk"), Tr("데모 테이프", "Demo Tape"), MediaStatus.Playing,
            TimeSpan.FromSeconds(74), TimeSpan.FromSeconds(212), true, true, true, false));
        Settings.Current.Animation = "reduced";
        SetHome(EditedHome);
        Home.SetApart("clipboard", true);
        Home.SetHeight(TokenViews.Chart, HomeGrid.High(8));
        w.Go(Mode.Root, "");
        w.ToggleHomeEdit();
        await Task.Delay(300);
        w.ChooseForQa("favorites");
        await Snap(w, dir, "e07-favorites");
        w.ChooseForQa("clipboard");
        await Snap(w, dir, "e19-split");
        w.ChooseForQa(TokenViews.Chart, part: true);
        await Snap(w, dir, "e05-graph");
        w.HoldByForQa(TokenViews.Chart, "clipboard", part: true);
        await Snap(w, dir, "e13-part-held");
        w.DropForQa();
        await Snap(w, dir, "e14-part-dropped");
        check("only the chart leaves the joined block", w.HomeForQa.Sheet!.Shown[TokenViews.Chart] is not null
            && w.HomeForQa.Sheet.Shown[TokenViews.Summary] is not null);
        w.ToggleHomeEdit();

        // Two independent seams, two modules apart. The chart has room to grow into the list below.
        const string chart = TokenViews.Chart, list = "threads", beside = "timers", commands = Home.CommandsKey;
        SetHome([(chart, 0, 0), (list, 0, 0), (beside, 1, 0), (commands, 1, 0)]);
        const int half = HomeGrid.Tracks / 2;
        Settings.Current.HomeRoom = 12;
        foreach (var (key, x, h) in new[] { (chart, 0, 5), (list, 0, 7), (beside, half, 7), (commands, half, 5) })
        {
            var block = Home.Of(key)!;
            (block.X, block.W, block.H) = (x, half, h);
        }
        w.ToggleHomeEdit();
        await Task.Delay(300);
        var grid = w.HomeForQa;
        w.ChooseForQa(chart);
        double down = grid.Sheet!.Box(beside).Bottom - grid.Sheet.Box(chart).Bottom;
        var by = new Vector(0, down);
        w.PullEdgeForQa(.5, 1, by, drop: false);
        await Snap(w, dir, "e31-level");
        check("a card's lower edge meets its neighbour", down > 0 && w.MarksForQa?.Lines.ShownForQa.Guide is not null
            && Math.Abs(grid.PreviewBox(chart).Bottom - grid.PreviewBox(beside).Bottom) < 1);
        var preview = grid.PreviewBox(chart);
        w.PullEdgeForQa(.5, 1, by);
        await Snap(w, dir, "e10-lower");
        check("the card keeps the preview height", grid.Sheet!.Page[chart] is { Own: true } kept && HomeGrid.High(kept.H) == preview.Height);
        w.UndoForQa();

        w.ChooseForQa(list);
        int rows = grid.Sheet!.Shown[list]!.Value.H;
        w.PullEdgeForQa(.5, 1, new Vector(0, -HomeGrid.Module));
        await Snap(w, dir, "e11-fewer-rows");
        check("a list pulled up one module keeps one row less", HomePrecision.Modules(grid.Sheet!.Box(list).Height) == rows - 1);
        w.UndoForQa();

        // The engine supplies every command. Only the rows laid out in the block are on screen.
        w.ChooseForQa(commands);
        await Snap(w, dir, "e23-commands");
        (string Id, string Title)[] Visible() => [.. Descendants(Block(grid, commands)!).OfType<Row>()
            .Where(r => r.IsVisible && r.Item is not null).Select(r => (r.Item!.Id, r.Item.Title))];
        var before = Visible();
        var place = grid.Sheet!.Shown[commands];
        if (before is [_, var second, ..] && Descendants(w).OfType<InvokeBorder>().FirstOrDefault(b =>
            b.IsVisible && b.ToolTip as string == Tr($"{second.Title} 빼기", $"Remove {second.Title}")) is { } cross)
        {
            ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(cross).GetPattern(PatternInterface.Invoke)!).Invoke();
            await Snap(w, dir, "e24-one-taken-out");
            var left = Visible();
            check("the cross removes just its command and the next fills the space", !HomeCommands.Picked(second.Id)
                && grid.Sheet!.Shown[commands] == place && left.Length == before.Length
                && left[..^1].SequenceEqual(before.Where(r => r.Id != second.Id))
                && before.All(r => r.Id != left[^1].Id));
            w.UndoForQa();
        }
        else check("the second command has a cross", false);

        w.ChooseForQa(commands);
        w.PullEdgeForQa(.5, 1, new Vector(0, 4 * HomeGrid.Module));
        w.ScrollForQa(0);
        Settings.Current.Animation = "on";
        w.HoldByForQa(commands, chart);
        await Task.Delay(600);
        await Snap(w, dir, "e27-long-list-held");
        w.DropForQa();
        for (int i = 1; i <= 5; i++)
        {
            await w.Dispatcher.InvokeAsync(() => w.Capture(System.IO.Path.Combine(dir, $"e29-on-its-way-{i}.png")), System.Windows.Threading.DispatcherPriority.Loaded);
            await Task.Delay(20);
        }
        await Task.Delay(600);
        await Snap(w, dir, "e30-there");
        check("the longer list keeps its extra rows across the drop", Visible().Length > before.Length);
        w.ToggleHomeEdit();

        // A block put between two others, and between those of a plate.
        Settings.Current.Animation = "reduced";
        (w.Width, w.Height) = (1184, 700);
        void Start(bool grouped = false)
        {
            HomeWidget[] cards =
            [
                new() { Key = beside, X = 0, W = half, H = 5, Apart = true, Count = 3 },
                new() { Key = list, X = half, W = half, H = 5, Apart = true, Count = 3 },
                new() { Key = chart, X = 0, W = 12, H = 4, Apart = true },
                new() { Key = commands, X = 0, W = 12, H = 4, Apart = true },
            ];
            if (grouped) cards[0].Group = cards[1].Group = "pair";
            var off = Home.Kinds.Where(k => cards.All(c => c.Key != k.key)).Select(k => new HomeWidget { Key = k.key, On = false });
            Settings.Current.Home = [.. cards, .. off];
            Settings.Current.HomeRoom = 13;
            w.ToggleHomeEdit();
            w.ChooseForQa(beside);
            w.UpdateLayout();
        }
        void Between()
        {
            var box = grid.Sheet!.Box(beside);
            w.HoldByForQa(chart, beside, at: new Point(box.Right + HomeGrid.Gap / 2, box.Top + box.Height / 2));
            w.DropForQa();
        }
        Start();
        Between();
        await Snap(w, dir, "e34-between");
        w.ToggleHomeEdit();
        Start(grouped: true);
        Between();
        await Snap(w, dir, "e37-joined");
        var last = grid.Sheet!.Box(commands);
        w.HoldByForQa(chart, commands, at: new Point(last.Left + last.Width / 2, last.Bottom - 8));
        w.DropForQa();
        await Snap(w, dir, "e38-apart");
        w.ChooseForQa(beside);
        w.PullEdgeForQa(1, .5, new Vector(-2000, 0), drop: false);
        await Snap(w, dir, "e39-limit");
        w.CancelEditForQa();
        w.ToggleHomeEdit();
    });
}
