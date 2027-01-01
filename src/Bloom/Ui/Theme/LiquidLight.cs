using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// Foreground materials only. The window behind them is the system backdrop.
internal static class LiquidLight
{
    private static readonly Brush DarkControl = Wash(0x1FFFFFFF, 0x12FFFFFF), LightControl = Wash(0xCAFFFFFF, 0x75FFFFFF);
    private static readonly Brush DarkRim = Edge(0x44FFFFFF, 0x0BFFFFFF, 0x1BFFFFFF);
    private static readonly Brush LightRim = Edge(0xEDFFFFFF, 0x80FFFFFF, 0x45262626);

    public static Brush Control(bool dark) => dark ? DarkControl : LightControl;
    public static Brush Rim(bool dark) => dark ? DarkRim : LightRim;

    private static readonly Brush DarkIsland = Wash(0x4B171717, 0x7B111111), LightIsland = Wash(0xB7FFFFFF, 0x7AF6F6F6);
    public static Brush Island(bool dark) => dark ? DarkIsland : LightIsland;

    private static readonly SolidColorBrush Green = Frozen(0xFF36F35F);

    private static SolidColorBrush Frozen(uint rgba)
    {
        var brush = new SolidColorBrush(Ink(rgba));
        brush.Freeze();
        return brush;
    }

    public static SolidColorBrush Reading(UsageSay limit)
    {
        var p = Theme.P;
        if (limit.Level.Ink() is { } warning) return warning;
        if (!Core.Settings.Current.UsageLeft) return p.Accent;
        return p.Dark && !p.ContrastTheme ? Green : p.Ok;
    }

    private static Color Ink(uint rgba) => Color.FromArgb((byte)(rgba >> 24), (byte)(rgba >> 16), (byte)(rgba >> 8), (byte)rgba);

    private static Brush Wash(uint a, uint b)
    {
        var wash = new LinearGradientBrush(Ink(a), Ink(b), 90);
        wash.Freeze();
        return wash;
    }

    private static Brush Edge(uint top, uint side, uint bottom)
    {
        var rim = new LinearGradientBrush
        {
            StartPoint = new Point(.33, 0),
            EndPoint = new Point(.67, 1),
            GradientStops = { new(Ink(top), 0), new(Ink(side), .28), new(Ink(side), .70), new(Ink(bottom), 1) },
        };
        rim.Freeze();
        return rim;
    }
}
