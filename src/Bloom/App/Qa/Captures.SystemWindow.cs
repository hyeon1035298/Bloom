using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    /// A work area too low for the first page with all of the parts.
    private const double SystemLow = 700;

    /// `--qa-set systemwindow`: the pages of the system window (Ui\System) over a made-up PC (MadeUpPc) in each style drawn and
    /// both themes, then in the dark one a network and a device at each step of joining and pairing it, the first page with
    /// other parts on it, pages of a PC that has nothing for them, the focus rings and the menus. They are drawn in a window
    /// off the screen (SystemStage), as the system window itself takes a place on a monitor.
    private static async Task SystemWindowScreens(Host host, Launcher w, string dir)
    {
        var parts = Settings.Current.SystemParts;
        string was = Settings.Current.UiStyle, at = "";
        async Task Take(string name, SystemPage page, MadeUpPc made, Func<SystemStage, Task>? act = null, double? high = null)
        {
            using var stage = new SystemStage(made, page, high);
            if (act is not null) await act(stage);
            await stage.Take(Path.Combine(dir, at + name + ".png"));
        }
        async Task Parts(string name, params PcPart[] shown)
        {
            Settings.Current.SystemParts = [.. shown.Select(p => p.Key)];
            await Take(name, SystemPage.Parts, MadeUpPc.WithAll());
            Settings.Current.SystemParts = null;
        }
        try
        {
            Settings.Current.SystemParts = null;
            foreach (string style in DrawnStyles)
            {
                Settings.Current.UiStyle = style;
                UiStyle.RaiseChanged();
                foreach (string theme in new[] { "light", "dark" })
                {
                    Theme.Apply(theme);
                    at = $"{style}-{theme}-";
                    await Take("parts", SystemPage.Parts, OneScreen());
                    await Take("wifi", SystemPage.Wifi, MadeUpPc.WithAll(), stage => Join(stage, null));
                    await Take("bluetooth", SystemPage.Bluetooth, MadeUpPc.WithAll());
                    await Take("sound", SystemPage.Sound, MadeUpPc.WithAll());
                    await Take("edit", SystemPage.Edit, MadeUpPc.WithAll());
                }
                await Take("wifi-connecting", SystemPage.Wifi, Slow(), stage => Join(stage, MadeUpPc.Password, PcJoinStep.Connecting));
                await Take("wifi-wrong", SystemPage.Wifi, MadeUpPc.WithAll(), stage => Join(stage, "longenough", PcJoinStep.WrongPassword));
                await Take("wifi-off", SystemPage.Wifi, new MadeUpPc { Wifi = false });
                await Take("wifi-none", SystemPage.Wifi, new MadeUpPc { Wifi = null });
                await Take("bluetooth-working", SystemPage.Bluetooth, Slow(), stage => Pair(stage, "Galaxy Buds3", PcPairStep.Working));
                await Take("bluetooth-same", SystemPage.Bluetooth, MadeUpPc.WithAll(), stage => Pair(stage, "Pixel 9", PcPairStep.SameNumber));
                await Take("bluetooth-type", SystemPage.Bluetooth, MadeUpPc.WithAll(), stage => Pair(stage, "Keychron K3", PcPairStep.TypeOnDevice));
                await Take("bluetooth-pin", SystemPage.Bluetooth, MadeUpPc.WithAll(), stage => Pair(stage, "HC-05", PcPairStep.EnterPin));
                await Take("bluetooth-failed", SystemPage.Bluetooth, MadeUpPc.WithAll(), async stage =>
                {
                    await Pair(stage, "HC-05", PcPairStep.EnterPin);
                    stage.Pages.Enter("0000");
                    await stage.Until(() => stage.Pc.Pairing is { Step: PcPairStep.Failed });
                });
                await Take("bluetooth-off", SystemPage.Bluetooth, new MadeUpPc { Bluetooth = false });
                await Take("sound-none", SystemPage.Sound, new MadeUpPc { Level = null, MicLevel = null, SpeakersMuted = null, MicMuted = null });

                await Take("parts-monitors", SystemPage.Parts, MadeUpPc.WithAll());
                await Take("parts-off", SystemPage.Parts, new MadeUpPc { Level = null, MicLevel = null, SpeakersMuted = null, MicMuted = null, Bluetooth = null });
                await Parts("parts-all", [.. PcPart.All]);
                await Parts("parts-lines", PcPart.Volume);
                await Parts("parts-keys", PcPart.DarkMode, PcPart.ScreenOff, PcPart.Capture, PcPart.NightLight, PcPart.DoNotDisturb);
                await Parts("parts-wide", PcPart.Mixer, PcPart.Power);
                await Parts("parts-nothing");
                Settings.Current.SystemParts = [.. PcPart.All.Select(p => p.Key)];
                await Take("parts-low", SystemPage.Parts, MadeUpPc.WithAll(), high: SystemLow);
                Settings.Current.SystemParts = null;
                await Take("rings", SystemPage.Parts, OneScreen(), stage => Rings<InvokeBorder>(stage));
                await Take("rings-lines", SystemPage.Parts, OneScreen(), stage => Rings<UprightSlider>(stage));
                await Take("rings-wifi", SystemPage.Wifi, MadeUpPc.WithAll(), async stage =>
                {
                    await Join(stage, null);
                    await Rings<InvokeBorder>(stage);
                });
                await SystemMenuScreens(Path.Combine(dir, at));
            }
        }
        finally
        {
            Settings.Current.SystemParts = parts;
            Settings.Current.UiStyle = was;
        }
    }

    private static MadeUpPc OneScreen()
    {
        var made = MadeUpPc.WithAll();
        made.Screens.RemoveAt(1);
        return made;
    }

    /// Joining and pairing do not end while the picture is taken.
    private static MadeUpPc Slow()
    {
        var made = MadeUpPc.WithAll();
        made.TakesMs = 5000;
        return made;
    }

    /// Opens the first network that wants a password and types there. `password`: is entered; null: it waits.
    private static async Task Join(SystemStage stage, string? password, PcJoinStep step = default)
    {
        stage.Pages.Press(stage.Pc.OtherNetworks().First(stage.Pc.WantsPassword));
        await stage.Settle();
        stage.Type(password ?? MadeUpPc.Password);
        if (password is null) return;
        stage.Pages.Enter(password);
        await stage.Until(() => stage.Pc.Joining?.Step == step);
    }

    private static async Task Pair(SystemStage stage, string name, PcPairStep step)
    {
        stage.Pages.Pair(stage.Pc.FoundDevices.First(d => d.Name == name));
        await stage.Until(() => stage.Pc.Pairing?.Step == step);
    }

    /// The focus ring on every `T` that Tab stops at.
    private static async Task Rings<T>(SystemStage stage) where T : FrameworkElement
    {
        await stage.Settle();
        foreach (var piece in stage.All<T>().Where(p => p.Focusable && p.IsVisible)) TutorialParts.RingForQa(piece);
    }

    private static async Task SystemMenuScreens(string start)
    {
        using var stage = new SystemStage(MadeUpPc.WithAll(), SystemPage.Parts, null);
        var ending = PcEnding.All(stage.Pc).First(e => e.Question is not null);
        await stage.TakeMenu(start + "menu-power.png", stage.Menus.Endings(stage.Frame), PcPart.Power.Name);
        await stage.TakeMenu(start + "menu-question.png", PopupMenu.Answers(stage.Menus.Yes(ending)), ending.Question!);
    }
}
