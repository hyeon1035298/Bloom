using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// The colours of the monitors the window layout draws (MonitorPicture), in both styles: a small desktop with a window
/// on it, told from Bloom's own planes by its cooler gray.
internal sealed partial class Palette
{
    /// A monitor's frame and the taskbar on it.
    public readonly SolidColorBrush ScreenFrame = new(), ScreenBar = new();

    /// The desktop, a little lighter at its top.
    public readonly LinearGradientBrush ScreenDesk = new([new(), new(default, 0.45), new(default, 1)], new Point(0.33, 0), new Point(0.67, 1));

    /// The window to move: its body, its title bar, the line round it and the lines that stand for what is in it.
    public readonly SolidColorBrush PaneBody = new(), PaneTitle = new(), PaneLine = new(), PaneMark = new();

    /// The place that window is in now: its dashed outline and its fill.
    public readonly SolidColorBrush GhostLine = new(), GhostFill = new();

    private void Screens(bool dark)
    {
        Set(ScreenFrame, dark ? 0xFF1B1B1F : 0xFF4A4E5A);
        Set(ScreenBar, dark ? 0xB818191E : 0xB8F4F4F5);
        Desktop(dark ? [0xFF4B5361, 0xFF353B48, 0xFF272A33] : [0xFFC9D0DC, 0xFFB4BDCC, 0xFF9FA9BB]);
        Set(PaneBody, dark ? 0xFF1B1D27 : 0xFFF4F4F5);
        Set(PaneTitle, dark ? 0xFF262936 : 0xFFE2E4EA);
        Set(PaneLine, dark ? 0x24FFFFFFu : 0x331F2127u);
        Set(PaneMark, dark ? 0xFF4A4F63 : 0xFFC3C7D1);
        Set(GhostLine, dark ? 0x6BECEDEE : 0x801F2127);
        Set(GhostFill, dark ? 0x0DFFFFFFu : 0x33FAFAFAu);
    }

    private void Desktop(uint[] colours)
    {
        for (int i = 0; i < colours.Length; i++) ScreenDesk.GradientStops[i].Color = C(colours[i]);
    }
}
