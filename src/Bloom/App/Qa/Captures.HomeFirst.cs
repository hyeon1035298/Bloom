using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Controls;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    /// `--qa-set homegrid-first`: the home of a first start in the window Bloom comes with and in a smaller one, with an AI
    /// tool on the PC and without: with nothing opened yet, that same home once its lists are full, and one that finds them full.
    private static Task HomeFirstScreens(Host host, Launcher w, string dir) =>
        OnMadeUpHome(host, w, dir, "homegrid-first", async (take, check) =>
        {
            var s = Settings.Current;
            var opened = Usage.Current.Items;
            double width = w.Width, height = w.Height;
            string style = s.UiStyle;
            foreach (string look in UiStyle.Keys)
                foreach (string theme in new[] { "dark", "light" })
                {
                    s.UiStyle = look;
                    UiStyle.RaiseChanged();
                    Theme.Apply(theme);
                    foreach (var (size, wide, high) in new[] { ("", Settings.DefaultWidth, Settings.DefaultHeight), ("-small", 860, 560) })
                    {
                        if (size.Length > 0 && theme == "light") continue;
                        (w.Width, w.Height) = (wide * Theme.Scale, high * Theme.Scale);
                        await Task.Delay(200);
                        foreach (string ai in new[] { "ai", "none" })
                        {
                            AiUsage.SetForQa(ai == "ai" ? MadeUpAccounts() : []);
                            foreach (var (what, fresh, full) in new[] { ("new", true, false), ("later", false, true), ("full", true, true) })
                            {
                                if (fresh) (s.Home, s.HomeRoom, s.HomeWide, s.HomeColumnCount) = (null, 0, HomeGrid.Tracks, 0);
                                Usage.Current.Items = [];
                                long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), step = 0;
                                if (full)
                                    foreach (var app in host.Apps.Apps.Take(DayList.Limit)) Usage.Current.Items[app.Id] = new Usage.Entry { Count = 3, Last = now - 60_000 * step++ };
                                string name = $"{look}-{theme}{size}-{ai}-{what}";
                                await take(name);
                                var sheet = w.HomeForQa.Sheet!;
                                var strip = w.HomeForQa.Children.OfType<Grid>().SelectMany(g => g.Children.OfType<HomeBlockView>()).Select(v => v.Icons).OfType<FavStrip>().Single();
                                check($"{name}: {sheet.Shown.High}/{sheet.Fit.Room} {string.Join(" ", sheet.Shown.Places.Select(p => $"{p.Key}:{p.X}+{p.W}x{p.H}"))}, every icon in sight and three rows in a list",
                                    strip.ExtentWidth <= strip.ViewportWidth + 0.5 && sheet.Shown.Places.All(p => p.Key != "recent" || p.H >= 5));
                            }
                        }
                    }
                }
            (w.Width, w.Height) = (width, height);
            Usage.Current.Items = opened;
            s.UiStyle = style;
            UiStyle.RaiseChanged();
        });
}
