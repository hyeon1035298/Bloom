using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Native;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    /// `--qa-set homesystem`: the home's 시스템 block over a made-up PC (MadeUpPc) in both styles and themes, the card and
    /// a tile chosen, muted, with nothing to play or record with, in a narrow column and a narrow launcher, and in 홈
    /// 편집. homesystem.txt: the block's rows, and whether its keys did what they should.
    private static async Task HomeSystemScreens(Host host, Launcher w, string dir)
    {
        var log = new StringBuilder();
        var real = PcSwitches.Now;
        string was = Settings.Current.UiStyle;
        var pc = HomePc();
        void Check(string what, bool ok) => log.AppendLine($"{(ok ? "ok    " : "FAILED")} {what}");
        async Task Take(string name, string? chosen = null)
        {
            Engine.ForgetPcForQa();
            w.Go(Mode.Root, "");
            await Task.Delay(300); // the radios answer behind it
            w.Refresh(true);
            if (chosen is not null) w.SelectRow(chosen);
            await Snap(w, dir, name);
        }
        try
        {
            PcSwitches.Now = pc;
            for (int i = 0; i < 60 && !host.Apps.Ready; i++) await Task.Delay(100);
            TokenStats.SetForQa(TokenDemo.View);
            Timers.Add("timer", Tr("집중", "Focus"), DateTime.Now.AddMinutes(25));
            Settings.Current.Home = null;
            Home.Set("tokens", true);
            Home.AddAt(Home.SystemKey, "usage", null, 0, 2);
            foreach (string style in DrawnStyles)
            {
                Settings.Current.UiStyle = style;
                UiStyle.RaiseChanged();
                foreach (string theme in new[] { "dark", "light" })
                {
                    Theme.Apply(theme);
                    await Take($"{style}-{theme}");
                    await Take($"{style}-{theme}-card", "sys:mute");
                    await Take($"{style}-{theme}-tile", "sys:mic");
                    await Take($"{style}-{theme}-off", "sys:bluetooth");
                }
            }
            // what the block meets now and then, in the other styles ("glass-x-…") and last in the default one, which the
            // keys are pressed in
            foreach (string style in DrawnStyles.Reverse())
            {
                string p = style == UiStyle.DefaultKey ? "x" : style + "-x";
                Settings.Current.UiStyle = style;
                UiStyle.RaiseChanged();
                Theme.Apply("dark");
                pc.SpeakersMuted = true;
                pc.Devices = [new("a", "스피커(Realtek High Definition Audio)", true), new("b", "Digital Audio Interface", false)];
                await Take($"{p}-muted");
                w.ToggleHomeEdit();
                await Take($"{p}-edit");
                w.ToggleHomeEdit();
                Home.SetCollapsed(Home.SystemKey, true);
                await Take($"{p}-folded");
                Home.SetCollapsed(Home.SystemKey, false);
                (pc.Level, pc.SpeakersMuted, pc.MicMuted, pc.Bluetooth, pc.Devices) = (null, null, null, null, []);
                await Take($"{p}-none");
                pc = HomePc();
                PcSwitches.Now = pc;
                double width = w.Width, split = Settings.Current.HomeSplit;
                Settings.Current.HomeRoom = 0;
                Settings.Current.HomeSplit = 0.3;
                await Take($"{p}-narrow-column");
                Settings.Current.HomeRoom = 0;
                Settings.Current.HomeSplit = split;
                foreach (int wide in new[] { 1000, 760 })
                {
                    w.Width = wide;
                    await Task.Delay(200);
                    await Take($"{p}-{wide}");
                }
                w.Width = width;
                await Take($"{p}-again", style != UiStyle.DefaultKey ? w.ResultIdsForQa().FirstOrDefault(id => id.StartsWith("timer:", StringComparison.Ordinal)) : null);
            }
            log.AppendLine("rows: " + string.Join(" ", w.ResultIdsForQa().Where(id => id.StartsWith("sys:", StringComparison.Ordinal))));
            await HomeSystemKeys(w, pc, Check);
        }
        finally
        {
            PcSwitches.Now = real;
            Engine.ForgetPcForQa();
            Settings.Current.UiStyle = was;
            TokenStats.Attach(null);
            File.WriteAllText(Path.Combine(dir, "homesystem.txt"), log.ToString());
        }
    }

    private static MadeUpPc HomePc() => new()
    {
        Level = 42,
        Devices = [new("a", Tr("스피커", "Speakers"), true), new("b", Tr("헤드폰", "Headphones"), false)],
    };

    private static bool LevelIs(MadeUpPc pc, int level) => pc.Level == level;

    /// The block's keys pressed on the search line one after another; `pc` is the made-up PC they act on.
    private static async Task HomeSystemKeys(Launcher w, MadeUpPc pc, Action<string, bool> check)
    {
        async Task Press(params Key[] keys)
        {
            foreach (var key in keys) w.QaPress(key);
            await Task.Delay(500); // what is set goes to the PC behind it
        }
        w.SelectRow("sys:mute");
        await Press(Key.Right);
        check($"Right on the volume: louder ({pc.Level})", pc.Level == 42 + VolumeLevel.Step);
        await Press(Key.Left, Key.Left);
        check($"Left on the volume: quieter ({pc.Level})", pc.Level == 42 - VolumeLevel.Step);
        await Press(Key.Enter);
        check($"Enter on the volume: muted, and still chosen ({w.Selected?.Id})", pc.SpeakersMuted == true && w.Selected?.Id == "sys:mute");
        await Press(Key.Down);
        check($"Down: the output device ({w.Selected?.Id})", w.Selected?.Id == "sys:output");
        await Press(Key.Right);
        check($"Right on what is pressed: the volume stays ({pc.Level})", pc.Level == 42 - VolumeLevel.Step);
        w.SelectRow("sys:mic");
        await Press(Key.Enter);
        check($"Enter on the microphone: off ({w.Selected?.Id})", pc.MicMuted == true && w.Selected?.Id == "sys:mic");
        w.SelectRow("sys:bluetooth");
        await Press(Key.Enter);
        check($"Enter on Bluetooth: on ({w.Selected?.Id})", pc.Bluetooth == true && w.Selected?.Id == "sys:bluetooth");
        string shown = string.Join(" ", Seen<PcLevelView>(w).SelectMany(Seen<TextBlock>).Select(t => new TextRange(t.ContentStart, t.ContentEnd).Text));
        check($"the line says the volume that was set ({shown})", shown.Contains(VolumeLevel.Words(42 - VolumeLevel.Step), StringComparison.Ordinal));
    }
}
