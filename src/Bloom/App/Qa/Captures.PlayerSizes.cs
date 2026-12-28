using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using Bloom.Core;
using Bloom.Music;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// --demo --qa-set playersizes: the mini player's screens at rest, in the sizes its window takes and in both gauge shapes,
/// from made-up songs, covers and devices. Nothing is played or opened.
internal static partial class Captures
{
    private static async Task PlayerSizeScreens(Host host, Launcher w, string dir)
    {
        if (!Demo.On) throw new InvalidOperationException("The playersizes set needs --demo.");
        var settings = Settings.Current;
        var was = (settings.PlayerMode, settings.GaugeShape, Pc: PcSwitches.Now);
        var queue = MusicPlayer.Queue;
        try
        {
            settings.PlayerMode = PlayerWays.Direct;
            PcSwitches.Now = MadeUpPc.WithAll();
            using var sound = PcState.Now.Want(PcWant.Sound);
            await Task.Delay(300);
            Empty(Path.Combine(dir, "empty.png"));
            foreach (var (name, artist) in new[] { ("새벽 산책", "데모 테이프"), ("Paper lanterns", "Studio"), ("First light on a road that goes on much longer than this window is wide", "Studio, with a long list of friends"), ("늦은 버스", "데모 테이프"), ("Low tide", ""), ("창가", "데모 테이프"), ("Last stop", "Studio") })
                queue.Add(new Track(Path.Combine(dir, name + ".wav"), name, artist));
            foreach (var shape in GaugeShapes.All)
            {
                settings.GaugeShape = GaugeShapes.Key(shape);
                queue.Index = 0;
                Dials(Path.Combine(dir, $"{settings.GaugeShape}-dial.png"));
                Lists(Path.Combine(dir, $"{settings.GaugeShape}-list.png"));
                Small(Path.Combine(dir, $"{settings.GaugeShape}-small.png"));
            }
            settings.GaugeShape = "line";
            host.Tools.Open("player");
            w.SetPinned(true);
            foreach (string theme in new[] { "dark", "light" })
            {
                Theme.Apply(theme);
                w.Go(Mode.Root);
                await Group(host, w, dir, $"{theme}-beside");
            }
            ((PlayerTool)host.Tools.Find("player")!.Tool).ShowListForQa(true);
            await Group(host, w, dir, "light-beside-list");
            host.Tools.Close(host.Tools.Find("player")!);
        }
        finally
        {
            queue.Clear();
            (settings.PlayerMode, settings.GaugeShape, PcSwitches.Now) = was;
            Theme.Apply(settings.Theme);
        }
    }

    private static readonly Size[] DialSizes = [new(312, 418), new(300, 600), new(300, 296), new(240, 360)], ListSizes = [new(312, PlayerPlan.ListHigh), new(300, 600), new(300, 380), new(300, 296)];

    private static void Empty(string file) => PlayerSheet(file, [.. DialSizes], static (tool, _) => { });

    private static void Dials(string file) => PlayerSheet(file, [.. DialSizes, DialSizes[0]], (tool, i) =>
    {
        if (i == DialSizes.Length) tool.ShowVolumeForQa();
        tool.SongForQa(Cover(i), TimeSpan.FromSeconds(74), TimeSpan.FromSeconds(212));
    });

    private static void Lists(string file) => PlayerSheet(file, ListSizes, (tool, i) =>
    {
        tool.ShowListForQa(true);
        tool.SongForQa(Cover(i), TimeSpan.FromSeconds(74), TimeSpan.FromSeconds(212));
    });

    private static void Small(string file) => PlayerSheet(file, [new(420, 180), new(300, 200), new(180, 360), PlayerPlan.Least, new(560, 460)], (tool, i) => tool.SongForQa(Cover(i), TimeSpan.FromSeconds(140), TimeSpan.FromSeconds(212)));

    private static ImageSource Cover(int i)
    {
        (byte, byte, byte)[] sky = [(0x2B, 0x2F, 0x4A), (0xF4, 0xEC, 0xD8), (0x18, 0x5A, 0x4B), (0xF2, 0x8C, 0xA8), (0x3A, 0x7B, 0xD5)], low = [(0xE5, 0x8A, 0x6D), (0xE9, 0xB9, 0x4A), (0xA8, 0xD0, 0x5F), (0xFD, 0xF0, 0xF2), (0x9B, 0x5D, 0xE5)];
        Color Of((byte r, byte g, byte b) c) => Color.FromRgb(c.r, c.g, c.b);
        const int side = 320;
        var art = new DrawingVisual();
        using (var dc = art.RenderOpen())
        {
            dc.DrawRectangle(new LinearGradientBrush(Of(sky[i % sky.Length]), Of(low[i % low.Length]), 80), null, new Rect(0, 0, side, side));
            dc.DrawEllipse(new SolidColorBrush(Of(low[(i + 1) % low.Length])), null, new Point(210, 130), 58, 58);
            dc.DrawGeometry(new SolidColorBrush(Of(sky[(i + 2) % sky.Length])), null, Geometry.Parse("M0,230 C60,200 130,210 190,236 S290,250 320,226 V320 H0 Z"));
        }
        var cover = new System.Windows.Media.Imaging.RenderTargetBitmap(side, side, 96, 96, PixelFormats.Pbgra32);
        cover.Render(art);
        cover.Freeze();
        return cover;
    }

    private static void PlayerSheet(string file, IReadOnlyList<Size> sizes, Action<PlayerTool, int> set)
    {
        var tools = new List<PlayerTool>();
        try
        {
            var windows = new List<FrameworkElement>();
            for (int i = 0; i < sizes.Count; i++)
            {
                var tool = new PlayerTool(static () => { });
                tools.Add(tool);
                windows.Add(PlayerSheet(tool, sizes[i]));
                set(tool, i);
            }
            SaveFloatSheet(file, [.. windows]);
        }
        finally
        {
            foreach (var tool in tools) tool.Closed();
        }
    }
}
