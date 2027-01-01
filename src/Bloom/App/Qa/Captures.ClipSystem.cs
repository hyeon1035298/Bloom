using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    /// clip-system: the system window over a made-up PC. The sound is set, a network joined, a device paired, and one program
    /// made quieter.
    private static Task SystemClip(Host host, Launcher w, string dir) => OnMadeUpHome(host, w, dir, "clip-system", async (_, check) =>
    {
        const double wide = 640, high = 700;
        using var stage = new ClipStage(wide, high, BackPicture("dark"));
        Theme.Apply("dark");
        var pc = MadeUpPc.WithAll();
        pc.TakesMs = 2000; // a few pictures' time, so that it is seen to go on
        using var made = new SystemStage(pc, SystemPage.Parts);
        await made.Settle();
        stage.Put(made.Frame, new Point(Math.Round((wide - made.Frame.ActualWidth) / 2), high - ClipEdge), () => Radii.Small, foot: true);

        using var clip = Film(stage, dir, "system");
        await clip.Go(new Point(wide * .8, high * .5), 0.04);
        await clip.Hold(0.3);
        await Set(made.All<UprightSlider>().First(), Knob.Output, 34, upright: true);

        await Press(SystemPages.Spot(PcPart.Wifi), 0.45);
        await clip.Hold(0.25);
        var network = made.Pc.OtherNetworks().First(made.Pc.WantsPassword);
        await Press(SystemPages.Spot(network), 0.45);
        await clip.Hold(0.25);
        await clip.Type(MadeUpPc.Password, made.Type, 24);
        await clip.Go(Called(made.Frame, Tr("연결", "Connect")), 0.35);
        await clip.Press();
        await clip.Hold(0.5);
        await ClipRecorder.Until(() => made.Pc.Joining is null);
        check("the network is joined", pc.Adapter!.Network == network.Name);
        await clip.Hold(0.6);

        await Back();
        await Press(SystemPages.Spot(PcPart.Bluetooth), 0.4);
        await clip.Hold(0.25);
        var device = made.Pc.FoundDevices.First(d => d.Name == "Galaxy Buds3");
        await Press(SystemPages.Spot(device), 0.45);
        await clip.Hold(0.5);
        await ClipRecorder.Until(() => made.Pc.Pairing is null);
        check("the device is paired", pc.Paired.Any(d => d.Name == device.Name));
        await clip.Hold(0.6);

        await Back();
        await Press(SystemPages.Spot(PcPart.Output), 0.4);
        await clip.Hold(0.3);
        var app = made.Pc.Mixer!.First(a => a.Name == "Spotify");
        await Set(made.All<LevelRail>().Where(s => s.IsVisible).ElementAt(1), Knob.Of(app), 18, upright: false);
        await clip.Hold(0.5);
        await Back();
        await clip.Hold(0.3);
        await Finish(clip, check);

        async Task Press(string place, double seconds)
        {
            var at = made.All<FrameworkElement>().First(e => e.IsVisible && AutomationProperties.GetAutomationId(e) == place);
            await clip.Go(at, seconds, 0.45);
            await clip.Press();
        }

        async Task Back()
        {
            await clip.Go(made.All<InvokeBorder>().First(b => b.IsVisible && Equals(b.ToolTip, Tr("뒤로", "Back"))), 0.35);
            await clip.Press();
            await clip.Hold(0.15);
        }

        // the handle of `line` is taken and goes to `to`
        async Task Set(FrameworkElement line, Knob knob, int to, bool upright)
        {
            double length = upright ? line.ActualHeight : line.ActualWidth;
            Point At(double level) => stage.Of(line, upright ? new Point(line.ActualWidth / 2, length * (1 - level / 100)) : new Point(length * level / 100, line.ActualHeight / 2));
            double from = ((ILevelSlider)line).Level;
            await clip.Go(At(from), 0.5);
            await clip.Grab(() => { });
            var (start, end) = (At(from), At(to));
            await clip.Go(end, 0.6, p => made.Pc.Set(knob, from + (to - from) * (p - start).Length / (end - start).Length));
            await clip.Hold(0.25);
        }
    });
}
