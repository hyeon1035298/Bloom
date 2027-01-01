using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    /// clip-look: 설정 › 테마 in front of the launcher. The style goes to 글래스 and 리퀴드 글래스, another accent colour is
    /// picked, and the windows let more of what is behind them through.
    private static Task LookClip(Host host, Launcher w, string dir) => OnMadeUpHome(host, w, dir, "clip-look", async (_, check) =>
    {
        const double wide = 1240, high = 744, launcherWide = 960, launcherHigh = 640, settingsWide = 680, settingsHigh = 480;
        var s = Settings.Current;
        var was = (s.Theme, s.UiStyle, s.Accent, s.GlassTransparency);
        s.Theme = "dark"; // a style picked draws the settings' own look anew
        ClipNotes();
        s.HomeSidebarHidden = true;
        using var stage = new ClipStage(wide, high, BackPicture("dark"));
        (w.Width, w.Height) = (launcherWide, launcherHigh);
        stage.Put(w.FrameForQa, new Point(ClipEdge, ClipEdge), () => Radii.Window);
        var sw = new SettingsWindow(host, "theme") { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false, Width = settingsWide, Height = settingsHigh };
        try
        {
            Theme.Apply("dark");
            SetClipHome(14, ("usage", 0, 12, 4), ("timers", 0, 4, 5), ("notes", 4, 4, 5), (Home.SystemKey, 8, 4, 5), ("week", 0, 12, 5));
            w.Go(Mode.Root, "");
            w.Refresh(true);
            sw.Show();
            await Task.Delay(700);
            var settings = (FrameworkElement)sw.Content;
            stage.Put(settings, new Point(wide - ClipEdge - settingsWide, high - ClipEdge - settingsHigh), () => Radii.Window);

            using var clip = Film(stage, dir, "look");
            await clip.Go(new Point(wide * .6, high * .86), 0.04);
            await clip.Hold(0.7);
            await Pick(Tr("글래스", "Glass"), 0.6);
            await clip.Hold(1.0);
            await Pick(Tr("리퀴드 글래스", "Liquid Glass"), 0.4);
            check("the style is " + s.UiStyle, s.UiStyle == UiStyle.LiquidKey);
            await clip.Hold(1.1);

            string colour = Accents.All.First(a => a.Key == "mint").Name;
            InvokeBorder Dot() => Seen<Swatches>(settings).First(d => d.IsVisible).Children.OfType<InvokeBorder>().First(d => Equals(d.ToolTip, colour));
            await clip.Go(Dot(), 0.5);
            await clip.Grab(() => Invoke(Dot()));
            await clip.Hold(0.9);

            // the handle of 창 투명도 is pulled
            LevelSlider Clear() => Seen<LevelSlider>(settings).First(l => l.IsVisible);
            WideSlider Line() => Seen<WideSlider>(Clear()).First();
            Point At(double v) => stage.Of(Line(), new Point(Line().ActualWidth * (v - GlassLook.Least) / (GlassLook.Most - GlassLook.Least), Line().ActualHeight / 2));
            const int to = GlassLook.Most;
            int from = s.GlassTransparency;
            var (start, end) = (At(from), At(to));
            await clip.Go(start, 0.5);
            await clip.Grab(() => { });
            await clip.Go(end, 1.2, p => Set((int)Math.Round(from + (to - from) * (p.X - start.X) / (end.X - start.X))));
            check($"the windows are {s.GlassTransparency}% clear", s.GlassTransparency == to);
            await clip.Hold(1.4);
            await Finish(clip, check, 0.5);

            void Set(int v) => ((IRangeValueProvider)UIElementAutomationPeer.CreatePeerForElement(Clear()).GetPattern(PatternInterface.RangeValue)!).SetValue(v);

            async Task Pick(string style, double seconds)
            {
                InvokeBorder Tile() => Seen<InvokeBorder>(Seen<StyleTiles>(settings).First(t => t.IsVisible)).First(t => System.Windows.Automation.AutomationProperties.GetName(t) == style);
                await clip.Go(Tile(), seconds);
                await clip.Grab(() => Invoke(Tile()));
            }
        }
        finally
        {
            sw.Close();
            (s.Theme, s.UiStyle, s.Accent, s.GlassTransparency) = was;
            Theme.Apply(s.Theme);
            UiStyle.RaiseChanged();
        }
    });
}
