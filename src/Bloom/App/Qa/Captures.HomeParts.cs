using System.Linq;
using System.Threading.Tasks;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    /// The launcher of `--qa-set homeparts`: both columns of parts in one picture, and too narrow for two.
    private const double PartsWide = 960, PartsHigh = 1080, PartsNarrow = 700;

    /// Its parts, column by column.
    private static readonly PcPart[][] PartColumns =
    [
        [PcPart.Volume, PcPart.Brightness, PcPart.Wifi, PcPart.Bluetooth, PcPart.Output, PcPart.Microphone, PcPart.MicrophoneVolume],
        [PcPart.DarkMode, PcPart.ScreenOff, PcPart.Capture, PcPart.NightLight, PcPart.DoNotDisturb, PcPart.Mixer, PcPart.Load, PcPart.NetworkSpeed, PcPart.Storage, PcPart.Battery, PcPart.Power],
    ];

    /// `--qa-set homeparts`: the PC's parts on the home (Ui\Home\Parts) over a made-up PC (MadeUpPc) in both styles and themes,
    /// one of each kind chosen, as low and as high as they go, one under another and in a wide column, over a PC that has
    /// nothing for them, and in 홈 편집.
    private static async Task HomePartScreens(Host host, Launcher w, string dir)
    {
        var real = PcSwitches.Now;
        string was = Settings.Current.UiStyle;
        var (width, height, columns) = (w.Width, w.Height, Settings.Current.HomeColumnCount);
        async Task Take(string name, PcPart? chosen = null)
        {
            w.Go(Mode.Root, "");
            w.Refresh(true);
            if (chosen is not null) w.SelectRow(chosen.HomeKey);
            await Snap(w, dir, name);
        }
        try
        {
            PcSwitches.Now = MadeUpPc.WithAll();
            for (int i = 0; i < 60 && !host.Apps.Ready; i++) await Task.Delay(100);
            Settings.Current.Home = null;
            foreach (var block in Home.Order()) block.On = false;
            (w.Width, w.Height, Settings.Current.HomeColumnCount) = (PartsWide, PartsHigh, PartColumns.Length);
            for (int column = 0; column < PartColumns.Length; column++)
                foreach (var part in PartColumns[column]) Home.Add(part.HomeKey, column, PartColumns.Length);
            foreach (string style in DrawnStyles)
            {
                Settings.Current.UiStyle = style;
                UiStyle.RaiseChanged();
                foreach (string theme in new[] { "dark", "light" })
                {
                    Theme.Apply(theme);
                    await Take($"{style}-{theme}");
                    foreach (var part in new[] { PcPart.Volume, PcPart.Wifi, PcPart.Output, PcPart.DarkMode, PcPart.Mixer, PcPart.Power }) await Take($"{style}-{theme}-{part.Key}", part);
                }
                Theme.Apply("dark");
                foreach (var (name, high) in new[] { ("least", 1d), ("most", 2000d) })
                {
                    Settings.Current.HomeRoom = 0;
                    foreach (var part in PcPart.All) Home.SetHeight(part.HomeKey, high);
                    await Take($"{style}-{name}");
                }
                Settings.Current.HomeRoom = 0;
                foreach (var part in PcPart.All) Home.SetHeight(part.HomeKey, null);
                w.Width = PartsNarrow; // one column
                await Task.Delay(200);
                await Take($"{style}-narrow");
                w.Width = PartsWide;
                Settings.Current.HomeRoom = 0;
                Home.SetSpan(PcPart.Mixer.HomeKey, 2);
                Home.SetSpan(PcPart.Volume.HomeKey, 2);
                await Take($"{style}-wide");
                Settings.Current.HomeRoom = 0;
                Home.SetSpan(PcPart.Mixer.HomeKey, 1);
                Home.SetSpan(PcPart.Volume.HomeKey, 1);
                PcSwitches.Now = new MadeUpPc { Level = null, MicLevel = null, SpeakersMuted = null, MicMuted = null, Bluetooth = null };
                await Take($"{style}-none");
                PcSwitches.Now = MadeUpPc.WithAll();
                w.ToggleHomeEdit();
                w.DrawerTabForQa(nameof(HomeTab.System));
                await Take($"{style}-edit");
                w.ToggleHomeEdit();
            }
        }
        finally
        {
            PcSwitches.Now = real;
            Settings.Current.UiStyle = was;
            (w.Width, w.Height, Settings.Current.HomeColumnCount) = (width, height, columns);
        }
    }
}
