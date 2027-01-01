using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    /// The home of the given settings, with sample content. A narrower window can fold it but never save the fold.
    private static Task HomeGridScreens(Host host, Launcher w, string dir)
    {
        var input = Settings.Current.PreviousHome?.State() ?? HomeState.Now();
        return OnMadeUpHome(host, w, dir, "homegrid", async (take, check) =>
        {
            Notices.TurnsForQa(SampleTasks(host, w));
            var usage = Settings.Current.UsageShape;
            UsageStates().First(x => x.Item1.EndsWith("-5", StringComparison.Ordinal)).Item2();
            Settings.Current.UsageShape = usage;
            double width = w.Width, height = w.Height;
            string before = Settings.Current.UiStyle;
            foreach (string style in UiStyle.Keys)
            {
                Settings.Current.UiStyle = style;
                UiStyle.RaiseChanged();
                foreach (string theme in new[] { "dark", "light" })
                {
                    string name = style + "-" + theme;
                    Theme.Apply(theme);
                    input.PutBack();
                    await take(name);
                    var kept = HomeState.Now();
                    var sheet = w.HomeForQa.Sheet!;
                    check($"{name}: {sheet.Window} {sheet.Shown.High}/{sheet.Fit.Room} {string.Join(" ", sheet.Shown.Places.Select(p => $"{(Home.IsPart(p.Key) ? "part" : p.Key)}:{p.X}+{p.W}x{p.H}"))}",
                        InPlace(w.HomeForQa));
                    if (sheet.Shown[Home.SystemKey] is { } system && kept.Blocks.Any(b => b.On && Home.IsPart(b.Key)))
                    {
                        var levels = kept.Blocks.Where(w => w.On && Home.IsPart(w.Key) && w.X == system.X && w.W == system.W).ToList();
                        check($"{name}: {levels.Count} levels on System", levels.Count >= 2 && levels.All(w => sheet.Shown[w.Identity] is null));
                    }
                    if (name == "default-dark")
                    {
                        foreach (int h in new[] { 900, 796 })
                        {
                            w.Height = h;
                            await Task.Delay(200);
                            input.PutBack();
                            await take(name + "-" + h);
                            var shorter = w.HomeForQa.Sheet!;
                            var page = shorter.Shown;
                            var fixedHeights = page.Places.Where(p => p.Own).Select(p => p.Key).ToHashSet();
                            var least = new HomeHeights(page.Tree!, page.Places, shorter.Fit, 1, fixedHeights);
                            bool fits = page.High == Math.Max(least.Most, shorter.Fit.Room)
                                && (page.High <= shorter.Fit.Room || shorter.Height > shorter.Window.Height && double.IsFinite(least.At(page.High)));
                            check($"{name}-{h}: {page.High}/{shorter.Fit.Room} after import, minimum {least.Most}", InPlace(w.HomeForQa) && fits);
                        }
                        w.Height = height;
                        kept.PutBack();
                        w.Refresh(true);
                        await Task.Delay(200);
                    }
                    w.Width = 700 * Theme.Scale;
                    await take(name + "-narrow");
                    check($"{name}: folded blocks in their places", InPlace(w.HomeForQa));
                    check($"{name}: a fold is not an edit", kept.Same(HomeState.Now()));
                    w.Width = width;
                    await Task.Delay(250);
                    check($"{name}: the wide home returns", w.HomeForQa.Sheet?.Shown.Same(sheet.Shown) == true);
                }
            }
            Notices.TurnsForQa();
            Settings.Current.UiStyle = before;
            UiStyle.RaiseChanged();
        });

        static bool InPlace(HomeColumns panel)
        {
            if (panel.Sheet is not { } sheet || sheet.Shown.Places.Count != panel.Children.Count) return false;
            foreach (FrameworkElement holder in panel.Children)
            {
                if (holder is not Grid { Tag: string key, Children: [HomeBlockView view] }) return false;
                var want = sheet.Box(key);
                var at = LayoutInformation.GetLayoutSlot(holder);
                if (want.IsEmpty || (want.Location - at.Location).Length > 1.5
                    || Math.Abs(want.Width - view.ActualWidth) > 1 || Math.Abs(want.Height - view.ActualHeight) > 1) return false;
            }
            return true;
        }
    }
}
