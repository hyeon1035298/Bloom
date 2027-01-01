using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    /// `--qa-set toolviews-rest`: the launcher's tools the other `toolviews` sets leave out, in the run's own style, dark
    /// and light, then the ones with large parts in the smallest launcher: the colour view (a colour typed, one picked
    /// with another before it, a gradient, none), a palette of a drawn poster, Bloom Lens and the text read from it, the
    /// quick links and one being made, a favorites folder, the commands, the recent files, the programs that run, the open
    /// windows and the installer. Nothing is run.
    private static async Task ToolRestScreens(Host host, Launcher w, string dir)
    {
        if (!Demo.On) throw new InvalidOperationException("the tool views show this PC's files and windows without --demo");
        var poster = Poster(dir);
        host.SetLensForQa(new Ocr.ScreenRect(-32000, -32000, poster.w, poster.h), poster.px);
        host.LastOcr = new Ocr.OcrOutput("마감은 10월 9일 금요일입니다.\nThe quick brown fox jumps over 13 lazy dogs.", [new("a", 0, 0, 1, 1), new("b", 0, 0, 1, 1)], "ko");
        var folder = Favorites.AddGroup(Tr("작업 도구", "Work tools"));
        foreach (var app in host.Apps.Apps.Take(4))
            Favorites.AddToGroup(folder.Id, new Favorites.Entry { Id = app.Id, Kind = app.Source == "uwp" ? "uwp" : "app", Title = app.Name, Target = app.Path });
        var snippet = UserCommands.New("snippet", Tr("메일 인사", "Mail greeting"), Tr("안녕하세요, {date} 회의 자료 보내드립니다.", "Hello, here are the notes for {date}."), "hi");
        UserCommands.Upsert(snippet);

        async Task Colours(string p)
        {
            await Shot(w, dir, p + "color-typed", Mode.Color, "#e05a8a");
            w.MoveForQa(5);
            await Snap(w, dir, p + "color-gradient");
            ColorBook.Add(Color.FromRgb(0xF2, 0xA5, 0x41));
            ColorBook.Add(Color.FromRgb(0x3C, 0x6E, 0x71));
            await Shot(w, dir, p + "color-picked", Mode.Color, "");
            await host.LensDo("palette");
            await Task.Delay(300);
            host.PickSwatch(2, false);
            await Snap(w, dir, p + "palette");
            await host.SetPaletteCount(PaletteExtract.MaxCount);
            await Snap(w, dir, p + "palette-most");
        }

        await Shot(w, dir, "color-none", Mode.Color, "");
        foreach (string theme in new[] { "dark", "light" })
        {
            Theme.Apply(theme);
            string p = theme + "-";
            await Colours(p);
            foreach (var (name, mode) in new Dictionary<string, Mode>
            {
                ["lens"] = Mode.Lens,
                ["ocr"] = Mode.Ocr,
                ["quicklinks"] = Mode.Quicklinks,
                ["commands"] = Mode.Commands,
                ["recent"] = Mode.Recent,
                ["processes"] = Mode.Processes,
                ["windows"] = Mode.Windows,
                ["winget"] = Mode.Winget,
            })
                await Shot(w, dir, p + name, mode, "");
            w.OpenGroup(folder.Id);
            await Snap(w, dir, p + "group");
            w.StartForm(host.Engine.CommandForm("snippet", null, null));
            await Snap(w, dir, p + "form");
        }
        double width = w.Width, height = w.Height;
        Theme.Apply("dark");
        foreach (var (wide, high) in new (double, double)[] { (1240, 600), (SmallWidth, SmallHeight), (600, 360) })
        {
            (w.Width, w.Height) = (wide, high);
            string p = $"s{wide:0}x{high:0}-";
            await Colours(p);
            await Shot(w, dir, p + "lens", Mode.Lens, "");
            await Shot(w, dir, p + "quicklinks", Mode.Quicklinks, "");
        }
        (w.Width, w.Height) = (width, height);
        UserCommands.Remove(snippet);
        Favorites.Remove(folder.Id);
    }
}
