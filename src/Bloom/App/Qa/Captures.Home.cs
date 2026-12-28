using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Lab;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set home`: a block lifted and dropped, a drawer tile, the keyboard's way through the rows, older homes
/// with their column splits converted in the chosen window, and a narrow view of the same page.
internal static partial class Captures
{
    private static async Task HomeScreens(Host host, Launcher w, string dir)
    {
        PcSwitches.Now = HomePc(); // every block on is the 시스템 block too
        Settings.Current.HomeRoom = 0;
        Settings.Current.Home = null;
        Settings.Current.HomeColumnCount = 0;
        Theme.Apply("dark");
        Timers.Add("timer", Tr("집중", "Focus"), DateTime.Now.AddMinutes(25));
        Timers.Add("reminder", Tr("회의", "Meeting"), DateTime.Now.AddHours(2));
        for (int i = 0; i < 60 && !host.Apps.Ready; i++) await Task.Delay(100);
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), step = 0;
        foreach (var app in host.Apps.Apps.Take(9)) Usage.Current.Items[app.Id] = new Usage.Entry { Count = 3, Last = now - 60_000 * step++ };
        Home.Set("clipboard", true);
        var log = new StringBuilder();
        void Note(string what) => log.AppendLine($"{what}: {Home.Arrangement()}");
        Note("defaults");
        await Shot(w, dir, "dark-h01-home", Mode.Root, "", 900);
        w.ToggleHomeEdit();
        await Task.Delay(500);
        await Snap(w, dir, "dark-h02-edit");
        w.HoldByForQa("week", "usage");
        await Snap(w, dir, "dark-h03-held");
        w.DropForQa();
        Note("week dropped");
        await Task.Delay(400);
        await Snap(w, dir, "dark-h04-dropped");
        // Drag a drawer tile to the block just placed.
        w.FoldDrawerForQa(false);
        w.ScrollForQa(0);
        await Task.Delay(300);
        w.HoldByForQa("threads", "week", card: true);
        await Snap(w, dir, "dark-h04b-tile-held");
        w.DropForQa();
        Note("threads' tile dropped");
        await Task.Delay(400);
        await Snap(w, dir, "dark-h04c-tile-dropped");
        w.FoldDrawerForQa(true);
        w.ScrollForQa(0);
        Home.SetCount("recent", 8);
        Home.SetCount("clipboard", 99); // bounded to Home.CountMax
        Home.SetCollapsed("usage", true);
        Home.MoveAcross("commands", -1, Home.Kept(), null);
        log.AppendLine($"counts: recent {Home.Count(Home.Of("recent")!)}, clipboard {Home.Count(Home.Of("clipboard")!)}");
        Note("changed");
        w.Refresh(true);
        await Task.Delay(400);
        await Snap(w, dir, "dark-h05-edit-changed");
        w.ScrollForQa(2000);
        await Snap(w, dir, "dark-h06-edit-bottom");
        w.ToggleHomeEdit();
        await Task.Delay(400);
        await Snap(w, dir, "dark-h07-home-changed");
        var keys = new StringBuilder("keys:");
        for (int i = 0; i < 6; i++)
        {
            keys.Append(" > ").Append(w.Selected?.Title);
            w.MoveForQa(1);
        }
        log.AppendLine(keys.ToString());
        await Snap(w, dir, "dark-h08-keys");
        Theme.Apply("light");
        w.ToggleHomeEdit();
        await Task.Delay(400);
        await Snap(w, dir, "light-h09-edit");
        // The tools follow the grid when the window is resized.
        double was = w.Width;
        w.Width = was <= Settings.DefaultWidth ? 1100 : 760;
        await Task.Delay(500);
        w.ScrollForQa(0);
        await Snap(w, dir, "light-h10-edit-resized");
        w.ToggleHomeEdit();
        // Convert two saved column splits and record the tracks each block gets.
        Theme.Apply("dark");
        string Widths() => string.Join(" / ", w.HomeForQa.Sheet!.Shown.Places.Select(p => $"{p.Key} {p.X}+{p.W}"));
        foreach (var (width, share, name) in new[] { (1000.0, 0.2, "dark-h11-split-1000"), (1300.0, 0.6, "dark-h12-split-1300") })
        {
            w.Width = width;
            Settings.Current.HomeRoom = 0;
            Settings.Current.HomeSplit = share;
            w.Refresh(true);
            await Task.Delay(500);
            w.ScrollForQa(0);
            await Snap(w, dir, name);
            log.AppendLine($"split {share} at {width}: columns {Widths()} of {w.HomeForQa.ActualWidth:0}");
        }
        // Import with the narrow side on the left and on the right, with sample token totals.
        double tall = w.Height;
        foreach (var k in Home.Kinds.Where(k => !LabHomeBlocks.Is(k.key)))
        {
            Home.Set(k.key, true);
            Home.SetCollapsed(k.key, false);
        }
        TokenStats.SetForQa(TokenDemo.View);
        w.Width = 1000;
        w.Height = 1500;
        foreach (var (share, name) in new[] { (0.2, "dark-h13-least-left"), (0.8, "dark-h14-least-right") })
        {
            Settings.Current.HomeRoom = 0;
            Settings.Current.HomeSplit = share;
            w.Refresh(true);
            await Task.Delay(700);
            w.ScrollForQa(0);
            await Snap(w, dir, name);
            w.ScrollForQa(5000);
            await Snap(w, dir, name + "-end");
            log.AppendLine($"every block, split {share}: columns {Widths()}; {Home.Arrangement()}");
        }
        w.Height = tall;
        Settings.Current.HomeSplit = 0.5;
        w.Width = was;
        await ColumnScreens(w, dir, log, Widths);
        File.WriteAllText(Path.Combine(dir, "home.txt"), log.ToString());
        Settings.Current.HomeRoom = 0;
        Settings.Current.Home = null;
        Settings.Current.HomeColumnCount = 0;
        Settings.Current.HomeSplit3 = null;
    }

    /// Conversion of each number of legacy columns, folding without changing them and a page of experiments.
    private static async Task ColumnScreens(Launcher w, string dir, StringBuilder log, Func<string> widths)
    {
        Settings.Current.HomeRoom = 0;
        Settings.Current.Home = null;
        Home.Set("clipboard", true);
        Home.Set("threads", true);
        // the defaults' right column split in two: the third column the commands and the lists
        foreach (string key in new[] { "recentfiles", "clipboard", "threads", "notes", "player", "commands" }) Home.Drop(key, null, null, 2, 3);
        double was = w.Width;
        foreach (string theme in new[] { "dark", "light" })
        {
            Theme.Apply(theme);
            for (int n = 1; n <= Home.MaxColumns; n++)
            {
                Settings.Current.HomeRoom = 0;
                Settings.Current.HomeColumnCount = n;
                w.Width = 1240;
                w.Refresh(true);
                await Task.Delay(500);
                w.ScrollForQa(0);
                await Snap(w, dir, $"{theme}-c{n}-home");
                w.ToggleHomeEdit();
                await Task.Delay(500);
                w.ScrollForQa(0);
                await Snap(w, dir, $"{theme}-c{n}-edit");
                w.ToggleHomeEdit();
                log.AppendLine($"{theme}, {n} picked at 1240: legacy layout converted to tracks {widths()}");
            }
        }
        // A narrow launcher folds the tracks, without changing settings or the width of the window.
        Theme.Apply("dark");
        foreach (var (width, name) in new[] { (900.0, "dark-c-fold-2"), (640.0, "dark-c-fold-1") })
        {
            w.Width = width;
            w.Refresh(true);
            await Task.Delay(500);
            w.ScrollForQa(0);
            await Snap(w, dir, name);
            w.ToggleHomeEdit();
            await Task.Delay(500);
            w.ScrollForQa(0);
            await Snap(w, dir, name + "-edit");
            w.ToggleHomeEdit();
            log.AppendLine($"narrowed to {width}: {Home.Picked()} kept, legacy layout converted to tracks {widths()}; {Home.Arrangement()}");
        }
        // 디자인 실험실's blocks over made-up experiments, three columns
        MadeUpExperiments();
        Settings.Current.HomeRoom = 0;
        Settings.Current.Home = null;
        foreach (var k in Home.Kinds) Home.Set(k.key, LabHomeBlocks.Is(k.key) || k.key == "favorites");
        Home.Drop(LabHomeBlocks.Lab, null, null, 0, 3);
        Home.Drop(LabHomeBlocks.Key(LabKind.ImagePrompt), null, null, 1, 3);
        Home.Drop(LabHomeBlocks.Key(LabKind.TypeQa), null, null, 1, 3);
        Home.Drop(LabHomeBlocks.Key(LabKind.Taste), null, null, 2, 3);
        Home.Drop(LabHomeBlocks.Key(LabKind.Frames), null, null, 2, 3);
        Settings.Current.HomeColumnCount = 3;
        double tall = w.Height;
        w.Width = 1240;
        w.Height = 900;
        foreach (string theme in new[] { "dark", "light" })
        {
            Theme.Apply(theme);
            w.Refresh(true);
            await Task.Delay(700);
            w.ScrollForQa(0);
            await Snap(w, dir, $"{theme}-c-lab");
        }
        Theme.Apply("dark");
        w.ToggleHomeEdit(); // the tools over the lab's blocks
        await Task.Delay(500);
        await Snap(w, dir, "dark-c-lab-edit");
        w.ToggleHomeEdit();
        log.AppendLine($"lab blocks: {Home.Arrangement()}; recent of every kind {string.Join(", ", LabHomeBlocks.Recent(null, 3).Select(s => s.Title))}");
        w.Height = tall;
        w.Width = was;
        w.Refresh(true);
    }

    /// A few experiments of each kind with titles, as the lab would have kept them (the run's data folder).
    private static void MadeUpExperiments()
    {
        string[][] titles =
        [
            ["Poster reference", "Night street"],
            ["Logo lettering", "Title card"],
            ["example.com", "Brand site"],
            ["Settings screen", "Home screen"],
        ];
        var kinds = Enum.GetValues<LabKind>();
        for (int k = 0; k < kinds.Length; k++)
            foreach (string title in titles[k])
            {
                var s = LabStore.New(kinds[k]);
                s.Title = title;
                s.Status = LabStatus.Done;
                LabStore.Save(s);
            }
    }
}
