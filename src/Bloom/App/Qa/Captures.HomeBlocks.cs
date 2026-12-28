using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    /// One of each shape of PC control, and every home block. A named subset (BLOOM_QA_BLOCKS, which may name any part of the
    /// PC) is drawn in both themes of the requested styles in a single run; without a list, use just the current look.
    /// BLOOM_QA_HEAD (None, Small, Large) is the heading chosen for each of them; without it they have their own.
    private static IEnumerable<string> SheetBlocks => Home.Kinds.Select(k => k.key)
        .Concat(PcPart.All.DistinctBy(p => p.Shape).Select(p => p.HomeKey));

    private static Task HomeBlockScreens(Host host, Launcher w, string dir) => OnMadeUpHome(host, w, dir, "homeblocks", async (_, check) =>
    {
        var keys = Environment.GetEnvironmentVariable("BLOOM_QA_BLOCKS")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (keys is not { Length: > 0 })
        {
            foreach (string key in SheetBlocks.Where(k => Features.Shows(k))) await BlockSheets(host, dir, key, "", check);
            return;
        }
        string was = Settings.Current.UiStyle;
        HomePlayer.SetForQa(HomeSamples.Song with { App = "Spotify", Cover = MadeUpCover() });
        try
        {
            foreach (var (style, theme) in DrawnLooks)
            {
                Settings.Current.UiStyle = style;
                Theme.Apply(theme);
                foreach (string key in keys)
                    if ((SheetBlocks.Contains(key) || Home.IsPart(key)) && Features.Shows(key)) await BlockSheets(host, dir, key, $"{style}-{theme}-", check);
                    else check($"Unknown or disabled block {key}", false);
            }
        }
        finally
        {
            HomePlayer.SetForQa(null);
            Settings.Current.UiStyle = was;
            Theme.Apply(Settings.Current.Theme);
        }
    });

    /// An evening over hills, for the player: a cover with a colour of its own.
    private static BitmapSource MadeUpCover()
    {
        const int side = 320;
        return MadeUpPicture(side, side, dc =>
        {
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x2B, 0x3A, 0x6E), Color.FromRgb(0xD9, 0x8E, 0x82), 90), null, new Rect(0, 0, side, side));
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0xF6, 0xDB, 0xB0)), null, new Point(side * 0.67, side * 0.55), side * 0.1, side * 0.1);
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0x33, 0x3A, 0x5E)), null, new Point(side * 0.3, side), side * 0.6, side * 0.27);
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0x1D, 0x22, 0x3C)), null, new Point(side * 0.8, side * 1.05), side * 0.7, side * 0.25);
        });
    }

    /// The sheets of block `key`, for each of its states.
    private static async Task BlockSheets(Host host, string dir, string key, string look, Action<string, bool> check)
    {
        foreach (var (state, set) in StatesOf(key))
        {
            await BlockSheet(host, dir, key, look, state, set, check);
        }
    }

    /// Each plate as wide as 1, 2, 3, 4, 6, 8 and 12 tracks. Split long sheets before the next row can take a picture over
    /// 4096 dip high, so even the tallest picture block can be checked at every size.
    /// `state`: what `key` is drawn with (StatesOf), which `set` brings about once the block is on the home. Samples stand in
    /// only where that has no name: one that has shows what there is, even nothing.
    private static async Task BlockSheet(Host host, string dir, string key, string look, string state, Action set, Action<string, bool> check)
    {
        const double across = 1240, between = 24, words = 18, maxHigh = 4096;
        double track = HomeGrid.Track(across);
        Settings.Current.Home = null;
        foreach (var k in Home.Kinds) Home.Set(k.key, k.key == key);
        Home.Set(key, true);
        if (Enum.TryParse(Environment.GetEnvironmentVariable("BLOOM_QA_HEAD"), out HomeHead head) && Home.Of(key) is { } headed) headed.Head = head;
        set();
        if (Home.Of(key) is { } on && Home.Count(on) > 0) Home.SetCount(key, Home.CountMax);
        if (key == "button" && Home.Of(key) is { } button) button.ButtonId = "timer:quick2";
        var sample = key == "picture" ? MadeUpCapture(640, 360) : null;
        Section? Made()
        {
            var s = (state.Length > 0 ? host.Engine.Glance(HomeState.Now()) : host.Engine.Glance(HomeState.Now(), out bool _)).Find(s => s.HomeKey == key);
            // Eight show whether a short second line can be filled by dropping a column.
            if (key == Home.CommandsKey && s is not null && s.Items.Count > 8) s.Items.RemoveRange(8, s.Items.Count - 8);
            if (s is not null && key is "recent" or "recentfiles" or "clipboard" or "notes" or "boards" or "threads" or "t3projects") FillList(s, key);
            if (s is { Strip: true })
            {
                s.Items.Clear();
                foreach (var command in SystemItems.Commands.Take(18))
                    s.Items.Add(new ResultItem { Id = command.Id, Icon = IconSpec.Of(command.Glyph), Title = command.Title });
                if (s.Items.Count > 1) s.Items[1].Title = "Bloom Space Cleaner";
            }
            if (s is not null && LabHomeBlocks.Is(key))
                for (int i = 0; i < 5; i++)
                    s.Items.Add(new ResultItem { Id = $"sample:{i}", Title = HomeSamples.Titles[i % 3], Subtitle = key == LabHomeBlocks.Lab ? s.Items[i % 4].Title : s.Title, Accessory = Engine.Ago(DateTime.Now.AddHours(-i)) });
            return s;
        }
        if (Made() is not { } first)
        {
            check($"{look}{key}{state}: is on the home", false);
            return;
        }
        var widths = new[] { 1, 2, 3, 4, 6, 8, HomeGrid.Tracks }.Select(t => (Tracks: t, Wide: HomeGrid.Wide(t, track)))
            .Select(p => (p.Tracks, p.Wide, Spec: HomeBlockView.SpecOf(first, p.Wide))).Where(p => p.Spec.Wide <= p.Wide + 1).ToArray();
        if (widths.Length == 0)
        {
            check($"{look}{key}{state}: fits a sheet", false);
            return;
        }
        // `chosen`: the row that is chosen on it, from 0
        SmoothBorder Plate(double wide, int h, string what, int chosen = -1)
        {
            var block = Made()!;
            if (sample is not null && h > HomeBlockView.SpecOf(block, wide).Least && block.Lay is { } make)
                block.Lay = at =>
                {
                    var body = make(at);
                    if (body.Card is PicturePlate image) image.Show(sample, "sample.png");
                    return body;
                };
            var view = new HomeBlockView(block, new HomeSpot(wide, h, Track: track));
            List<Row> rows = [.. block.Items.Take(view.Rows).Select(item => item.Data switch
            {
                Func<ResultItem, Row> own => own(item),
                LabHomeBlocks.Drop => Ui.Row.DropTile(item),
                _ => Ui.Row.Result(item, Ui.Row.HomeHeight),
            })];
            foreach (var row in rows) view.Add(row);
            var plate = new SmoothBorder { Background = block.Plate == HomeSurface.Clear ? null : Theme.P.Card, CornerRadius = Radii.Card, Child = view };
            plate.Measure(new Size(wide, HomeGrid.High(h)));
            check(what, view.Fits());
            if (chosen >= 0 && chosen < rows.Count) rows[chosen].Selected = true;
            if (chosen >= 0 && view.Icons is { Items.Count: > 0 } icons) icons.Select(chosen % icons.Items.Count);
            return plate;
        }
        async Task Take(Canvas sheet, double wide, double high, string name)
        {
            (sheet.Width, sheet.Height) = (wide, high);
            sheet.Measure(new Size(wide, high));
            sheet.Arrange(new Rect(0, 0, wide, high));
            await Task.Delay(150); // icons come late
            sheet.UpdateLayout();
            var picture = new RenderTargetBitmap((int)Math.Ceiling(wide), (int)Math.Ceiling(high), 96, 96, PixelFormats.Pbgra32);
            picture.Render(sheet);
            Save(picture, Path.Combine(dir, name + ".png"));
        }

        string file = look + key.Replace(':', '-') + state;
        if (first.Items.Count > 0)
        {
            // each width at its usual height, one row after another chosen
            var sheet = new Canvas { Background = Theme.P.Solid };
            double x = between, low = 0;
            int row = 0;
            foreach (var (tracks, wide, spec) in widths)
            {
                var plate = Plate(wide, spec.Usual, $"{look}{key}{state} {tracks} x {spec.Usual}, chosen", row++ % first.Items.Count);
                Canvas.SetLeft(plate, x);
                Canvas.SetTop(plate, between);
                sheet.Children.Add(plate);
                x += wide + between;
                low = Math.Max(low, HomeGrid.High(spec.Usual) + 2 * between);
            }
            await Take(sheet, x, low, file + "-chosen");
        }
        int page = 0;
        for (int start = widths.Min(p => p.Spec.Least); start <= HomeSpec.Most;)
        {
            int last = start;
            double high = between + words + HomeGrid.High(start) + between;
            while (last < HomeSpec.Most && (high += words + HomeGrid.High(last + 1) + between) <= maxHigh) last++;
            var sheet = new Canvas { Background = Theme.P.Solid };
            double x = between, low = 0;
            foreach (var (tracks, wide, spec) in widths)
            {
                double y = between;
                for (int h = start; h <= last; h++)
                {
                    if (!spec.Has(h)) continue;
                    var plate = Plate(wide, h, $"{look}{key}{state} {tracks} x {h}");
                    var said = Theme.T($"{tracks} x {h}{(h == spec.Usual ? " *" : "")}", 11, Theme.P.TextFaint);
                    Canvas.SetLeft(said, x);
                    Canvas.SetTop(said, y);
                    Canvas.SetLeft(plate, x);
                    Canvas.SetTop(plate, y += words);
                    sheet.Children.Add(said);
                    sheet.Children.Add(plate);
                    y += HomeGrid.High(h) + between;
                }
                x += wide + between;
                low = Math.Max(low, y);
            }
            start = last + 1;
            if (sheet.Children.Count > 0) await Take(sheet, x, low, page++ == 0 ? file : $"{file}-{page}");
        }
    }

    private static void FillList(Section s, string key)
    {
        var seed = s.Items.Count > 0 ? s.Items.ToArray() : HomeSamples.Files.ToArray();
        s.Items.Clear();
        for (int i = 0; i < DayList.Limit; i++)
        {
            var source = seed[i % seed.Length];
            s.Items.Add(new ResultItem
            {
                Id = source.Id + i,
                Kind = source.Kind,
                Icon = source.Icon,
                Tip = source.Tip,
                Title = i == 2 ? source.Title + " 2026 Final Review" : source.Title,
                Subtitle = key switch
                {
                    "recent" => Tr("앱", "App"),
                    "recentfiles" => i % 2 == 0 ? "Documents" : "Pictures",
                    "t3projects" => source.Subtitle,
                    _ => null,
                },
                Accessory = Engine.Ago(DateTime.Now.AddMinutes(-12 * (i + 1))),
            });
        }
        DayList.Bind(s, key is "notes" or "t3projects");
    }
}
