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

/// `--qa-set home`: the home at the launcher's size (settings.json's width and height): as it comes, in 홈 편집, a
/// block held over another place (lifted, the gap open) and let go, "+ 블록 추가" opened and a hidden block's card held
/// over the columns and let go, rows · folds · columns changed, the keyboard's way through it, then sized across the
/// two columns' width while edited, then about 1000 and 1300 wide with the columns' split dragged, then every block on
/// with each column in turn at its least; then the columns picked (HomeColumns): 1, 2 and 3, dark and light, in and out
/// of 홈 편집 with the picker, the launcher widened by a pick, narrowed by hand until 3 fold into fewer, and 디자인
/// 실험실's blocks over a few made-up experiments. The arrangement after each change, the rows the keys went to, the
/// columns' widths and the launcher's widths in home.txt.
internal static partial class Captures
{
    private static async Task HomeScreens(Host host, Launcher w, string dir)
    {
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
        w.HoldForQa("week", false, 0.55, 0.02); // over the right column's top (one column: the top)
        await Snap(w, dir, "dark-h03-held");
        w.DropForQa();
        Note("week dropped");
        await Task.Delay(400);
        await Snap(w, dir, "dark-h04-dropped");
        // "+ 블록 추가": its cards, then one dragged up to the left column's top (the list scrolled there) and let go
        w.ToggleAddForQa();
        await Task.Delay(400);
        await Snap(w, dir, "dark-h04b-picker");
        w.ScrollForQa(0);
        await Task.Delay(300);
        w.HoldForQa("threads", true, 0.25, 0.08);
        await Snap(w, dir, "dark-h04c-card-held");
        w.DropForQa();
        Note("threads' card dropped");
        await Task.Delay(400);
        await Snap(w, dir, "dark-h04d-card-dropped");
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
        // sized across the two columns' width while it is edited: the tools follow the new layout
        double was = w.Width;
        w.Width = was < HomeColumns.TwoColumnWidth ? 1100 : 760;
        await Task.Delay(500);
        w.ScrollForQa(0);
        await Snap(w, dir, "light-h10-edit-resized");
        w.ToggleHomeEdit();
        // the columns' split as dragged: about 1000 wide pulled left to its least, about 1300 wide at 60 % with the
        // handle lit as the mouse shows it
        Theme.Apply("dark");
        var splitter = w.HomeForQa.SplitterForQa();
        string Widths() => string.Join(" / ", Enumerable.Range(0, w.HomeForQa.Count).Select(c => w.HomeForQa.ColumnWidthForQa(c).ToString("0", System.Globalization.CultureInfo.InvariantCulture)));
        foreach (var (width, share, name) in new[] { (1000.0, 0.2, "dark-h11-split-1000"), (1300.0, 0.6, "dark-h12-split-1300") })
        {
            w.Width = width;
            Settings.Current.HomeSplit = share;
            w.Refresh(true);
            splitter.LitForQa = share > 0.5;
            await Task.Delay(500);
            w.ScrollForQa(0);
            await Snap(w, dir, name);
            log.AppendLine($"split {share} at {width}: columns {Widths()} of {w.HomeForQa.ActualWidth:0}");
        }
        splitter.LitForQa = false;
        // every block on (the token ones with made-up numbers), the split at its least each way: each block once in a
        // column ColumnMin wide (BLOOM_DESIGN_CHECK reports a text cut there)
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
        Settings.Current.Home = null;
        Settings.Current.HomeColumnCount = 0;
        Settings.Current.HomeSplit3 = null;
    }

    /// The columns picked: the defaults spread over three, then 1, 2 and 3 in each theme in and out of 홈 편집; a pick on
    /// the default launcher widening it; the launcher narrowed until three fold into two and one; the lab's blocks over a
    /// few made-up experiments (in this run's own data folder).
    private static async Task ColumnScreens(Launcher w, string dir, StringBuilder log, Func<string> widths)
    {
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
                log.AppendLine($"{theme}, {n} picked at 1240: {w.HomeForQa.Count} laid out, columns {widths()}");
            }
        }
        // the default launcher, one column picked, then 3 picked in 홈 편집: widened to hold them
        Theme.Apply("dark");
        Settings.Current.HomeColumnCount = 1;
        (Settings.Current.Width, w.Width) = (Settings.DefaultWidth, Settings.DefaultWidth * Theme.Scale);
        w.Refresh(true);
        w.ToggleHomeEdit();
        await Task.Delay(500);
        await Snap(w, dir, "dark-c-pick-before");
        w.PickColumns(3);
        await Task.Delay(700);
        w.ScrollForQa(0);
        await Snap(w, dir, "dark-c-pick-widened");
        log.AppendLine($"picked 3 on the default launcher: kept width {Settings.Current.Width}, window {w.ActualWidth:0} at x {w.Left:0} (off every screen as it was), {w.HomeForQa.Count} laid out, columns {widths()}");
        w.ToggleHomeEdit();
        // narrowed by hand: three fold into two, then one; the pick stays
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
            log.AppendLine($"narrowed to {width}: {Home.Picked()} picked, {w.HomeForQa.Count} laid out, columns {widths()}; {Home.Arrangement()}");
        }
        // 디자인 실험실's blocks over made-up experiments, three columns
        MadeUpExperiments();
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
