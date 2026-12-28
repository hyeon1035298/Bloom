using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    /// Files held over a home and a list without handing any of them to a tool.
    private static Task DropStripScreens(Host host, Launcher w, string dir) =>
        OnMadeUpHome(host, w, dir, "dropstrip", async (_, check) =>
        {
            var s = Settings.Current;
            var (style, lab) = (s.UiStyle, s.LabOn);
            s.LabOn = true;
            foreach (string look in UiStyle.Keys)
                foreach (string theme in new[] { "dark", "light" })
                {
                    s.UiStyle = look;
                    UiStyle.RaiseChanged();
                    Theme.Apply(theme);
                    string name = look + "-" + theme;
                    w.Width = (theme == "light" ? LauncherSize.MinWidth : 1000) * Theme.Scale;
                    w.Height = 720 * Theme.Scale;
                    w.Go(Mode.Root, "");
                    w.Refresh(true);
                    await Task.Delay(300);
                    var before = w.HomeForQa.Sheet!.Shown;
                    if (name == "default-dark") await Snap(w, dir, name + "-before");
                    await Over("home", ["proof.png"], 4, 2);
                    check(name + ": same home", before.Same(w.HomeForQa.Sheet!.Shown));
                    w.Go(Mode.Threads, "");
                    await Task.Delay(300);
                    int rows = w.QaRowCount;
                    await Over("list", ["type.ttf", "clip.mp4"], 3, 0);
                    check(name + ": same list", rows > 0 && w.QaRowCount == rows);
                    if (name == "default-dark") await Over("folders", [dir], 0, -1);

                    async Task Over(string what, string[] files, int fields, int lit)
                    {
                        var strip = w.ShowDropStrip(files, lit);
                        await Task.Delay(230);
                        await Snap(w, dir, name + "-" + what);
                        var at = strip.TranslatePoint(default, w.FrameForQa);
                        check(name + " " + what + ": at the foot", Math.Abs(at.X - 20) <= 2 && Math.Abs(strip.ActualHeight - HomeCard.Least) <= 1
                            && Math.Abs(at.Y + strip.ActualHeight + 20 - w.FrameForQa.ActualHeight) <= 2);
                        check(name + " " + what + ": places", fields == 0 ? strip.FoldersOnly
                            : strip.Child is Grid g && g.Children.Count == fields && g.Children.Cast<FrameworkElement>().All(f => Math.Abs(f.ActualWidth - ((FrameworkElement)g.Children[0]).ActualWidth) <= 1));
                        w.HideDropStrip();
                        await Task.Delay(250);
                        check(name + " " + what + ": gone", strip.Parent is null);
                    }
                }
            (s.UiStyle, s.LabOn) = (style, lab);
            UiStyle.RaiseChanged();
        });
}
