using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Addons;
using Bloom.Core;
using Bloom.Native;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set taskbar-edit`: 작업표시줄 꾸미기 beside a made-up taskbar along the top, the bottom and the left of the main
/// screen: a part chosen, none chosen, every icon shown, and the hidden island; then the card alone with the settings of
/// each part, its shadow round it. In both styles, both themes and the run's language. No taskbar is asked. Needs the
/// add-on's files next to Bloom or in the data folder's downloads.
internal static partial class Captures
{
    private static async Task TaskbarEditScreens(Host host, Launcher w, string dir)
    {
        var addon = AddonHub.Taskbar;
        if (addon is not { Schema: { } schema, Values: { } values })
        {
            Log.Write("qa taskbar-edit: no add-on schema next to Bloom");
            return;
        }
        Directory.CreateDirectory(addon.DataDir);
        string stateFile = Path.Combine(addon.DataDir, AddonProtocol.StateFile);
        File.WriteAllText(stateFile, QaState([("작업", "Work", [0, 1, 2, 3]), ("관리", "Manage", [4, 5])], true).ToJsonString());
        var settings = Settings.Current;
        string was = settings.UiStyle;
        settings.ExportUsage = true; // set directly: no lookup starts from a QA run
        values.Set("usage.enabled", true);
        values.Set("media.enabled", false);
        values.Set("tray.hideVolume", false);
        values.Set("tray.hideNetwork", false);
        values.Set("island.enabled", true);
        values.Set("island.showClock", true);
        values.Set("island.showUsage", true);
        var stage = new Window { WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, SizeToContent = SizeToContent.WidthAndHeight };
        stage.Show();
        string folder = Tr("작업", "Work");
        var info = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        Win32.GetMonitorInfo(Win32.MonitorFromPoint(default, Win32.MONITOR_DEFAULTTOPRIMARY), ref info);
        int high = info.rcMonitor.Bottom;
        var top = TaskbarLayout.Read(
            $$"""
            {"mode":1,"there":true,"edge":1,"dpi":96,"taskbar":[0,0,1920,56],"parts":[{"id":"bar","rect":[500,2,1420,54]},{"id":"start","rect":[510,3,557,53]},
            {"id":"folder","name":"{{folder}}","rect":[557,3,603,53]},{"id":"running","rect":[603,3,649,53]},{"id":"usage","rect":[930,8,1010,48]},{"id":"tray.network","rect":[1220,8,1252,48]},
            {"id":"tray.volume","rect":[1252,8,1284,48]},{"id":"clock","rect":[1300,3,1367,53]}]}
            """)!;
        var bottom = Moved(top, 2, r => new Int32Rect(r.X, r.Y + high - 56, r.Width, r.Height));
        var left = Moved(top, 3, r => new Int32Rect(r.Y, r.X, r.Height, r.Width));
        var island = top with
        {
            View = TaskbarView.Island,
            Parts = [new("island", "", new Int32Rect(800, 0, 320, 35)), new("clock", "", new Int32Rect(816, 3, 70, 29)), new("usage", "", new Int32Rect(890, 3, 90, 29))],
        };
        foreach (string style in UiStyle.Keys)
        {
            settings.UiStyle = style;
            foreach (string theme in new[] { "dark", "light" })
            {
                Theme.Apply(theme);
                UiStyle.RaiseChanged();
                string name = Path.Combine(dir, $"{Lang.Code}-{style}-{theme}");
                foreach (var (layout, edge) in new[] { (top, "top"), (bottom, "bottom"), (left, "left"), (island, "top-island"), (Moved(island, 2, r => new Int32Rect(r.X, high - r.Y - r.Height, r.Width, r.Height)), "bottom-island") })
                {
                    var edit = TaskbarEdit.ForQa(host, addon, schema, values, layout);
                    var card = edit.CardForQa.ViewForQa;
                    edit.CardForQa.Content = edit.OutlinesForQa.Content = null;
                    edit.OutlinesForQa.Show(layout);
                    edit.Pick("usage");
                    await Scene(edit, layout, $"{name}-{edge}-usage.png");
                    if (layout.Upright)
                    {
                        edit.Close();
                        continue;
                    }
                    edit.Pick("");
                    await Scene(edit, layout, $"{name}-{edge}-none.png");
                    if (layout.View == TaskbarView.Bar)
                    {
                        edit.CardForQa.ShowAllForQa();
                        await Scene(edit, layout, $"{name}-{edge}-more.png");
                    }
                    string[] parts = layout == top ? ["bar", "start", "folder", "running", TaskbarEdit.NewFolder, "app", "media", "clock", "tray.volume", "tray.bell"] : layout == island ? ["island", "clock", "media"] : [];
                    foreach (string part in parts)
                    {
                        edit.Pick(part, part == "folder" ? folder : "");
                        await Shot(card, $"{name}-{layout.View}-{part}.png");
                    }
                    edit.Close();
                    if (layout != island) continue;
                    var pads = new IslandPads { Width = 1200, Height = 43 };
                    pads.Point(IslandPlace.End);
                    pads.Lay(layout, new Int32Rect(0, 0, 1200, 43), layout.Parts[0]);
                    await Shot(pads, $"{name}-{layout.View}-pads.png");
                }
            }
        }
        stage.Close();
        File.Delete(stateFile);
        settings.UiStyle = was;
        UiStyle.RaiseChanged();

        static TaskbarLayout Moved(TaskbarLayout l, int edge, Func<Int32Rect, Int32Rect> to) =>
            l with { Edge = edge, Taskbar = to(l.Taskbar), Parts = l.Parts.Select(p => p with { Rect = to(p.Rect) }).ToArray() };

        // the taskbar, its outlines and the card where they are on the screen, over a plain ground
        async Task Scene(TaskbarEdit edit, TaskbarLayout layout, string file)
        {
            const int Round = 24;
            stage.Content = edit.CardForQa.ViewForQa; // in a window, as it is measured in the app
            await stage.Dispatcher.InvokeAsync(edit.CardForQa.Refit, DispatcherPriority.ApplicationIdle);
            stage.Content = null;
            var (outlines, strip) = edit.OutlinesForQa.ViewForQa;
            var (at, b) = (edit.CardForQa.AtForQa, layout.Bounds);
            var seen = Rect.Intersect(Rect.Inflate(Rect.Union(at, new Rect(b.X, b.Y, b.Width, b.Height)), Round, Round), new Rect(0, 0, info.rcMonitor.Right, high));
            var desk = new Canvas { Width = seen.Width, Height = seen.Height, ClipToBounds = true, Background = Theme.P.Dark ? new LinearGradientBrush(Color.FromRgb(0x2A, 0x4C, 0x42), Color.FromRgb(0x14, 0x22, 0x20), 70) : new LinearGradientBrush(Color.FromRgb(0xCD, 0xD7, 0xE6), Color.FromRgb(0x9F, 0xB0, 0xC7), 70) };
            void Put(FrameworkElement e, double x, double y)
            {
                Canvas.SetLeft(e, x - seen.X);
                Canvas.SetTop(e, y - seen.Y);
                desk.Children.Add(e);
            }
            foreach (var p in layout.Parts)
            {
                bool whole = p.Id is "bar" or "island";
                var piece = TaskbarPiece.Of(layout.View, schema, p.Id);
                Put(new SmoothBorder
                {
                    Width = p.Rect.Width,
                    Height = p.Rect.Height,
                    CornerRadius = p.Id == "island" ? IslandPads.Hanging(layout.Edge, 16) : new CornerRadius(26),
                    Background = whole ? Theme.P.Solid : null,
                    Child = whole ? null : new Viewbox { StretchDirection = StretchDirection.DownOnly, Child = piece is null ? TaskbarPieceArt.Folder() : piece.Tile ? TaskbarPieceArt.Of(piece, values) : Theme.Glyph(piece.Glyph, 16, Theme.P.Text) },
                }, p.Rect.X, p.Rect.Y);
            }
            (outlines.Width, outlines.Height) = (strip.Width, strip.Height);
            Put(outlines, strip.X, strip.Y);
            double m = TaskbarEditFloat.MarginForQa * Theme.Scale;
            Put(edit.CardForQa.ViewForQa, at.X - m, at.Y - m);
            await Shot(desk, file);
            desk.Children.Clear();
        }

        async Task Shot(FrameworkElement el, string file)
        {
            stage.Content = el;
            await Task.Delay(100);
            await stage.Dispatcher.InvokeAsync(() => Shots.Save(el, file), DispatcherPriority.ApplicationIdle);
            stage.Content = null;
        }
    }
}
