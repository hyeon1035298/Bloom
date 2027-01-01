using System;
using Bloom.Native;

namespace Bloom.Ui;

/// The launcher's size as the settings keep it (Settings.Width/Height: dip at 100 %, before 설정 > 테마 > 글자와 창 크기) and as a
/// screen shows it (physical pixels: the kept size times the zoom and the screen's scale, never past the work area).
internal static class LauncherSize
{
    /// The least it can be sized to by hand (dip at 100 %): the chat's footer hints and the calendar's six weeks still fit.
    public const int MinWidth = 600, MinHeight = 360;

    internal static bool WorkChanged(int message, long what)
    {
        const int WM_DPICHANGED = 0x02E0, WM_SETTINGCHANGE = 0x001A, SPI_SETWORKAREA = 0x002F;
        return message == WM_DPICHANGED || message == WM_SETTINGCHANGE && what == SPI_SETWORKAREA || ScreenWatch.Changed(message, what);
    }

    /// The size to keep for a window of `width` × `height` physical pixels shown at `scale` (the zoom times the screen's).
    public static (int width, int height) Unscaled(int width, int height, double scale) =>
        ((int)Math.Round(width / scale), (int)Math.Round(height / scale));

    /// The window in physical pixels for the kept size at `scale` (the zoom times the screen's), no wider or taller than
    /// the monitor's work area `work` (another monitor, a lower resolution).
    public static (int width, int height) Fit(int width, int height, double scale, Win32.RECT work) =>
        ((int)Math.Min(Math.Round(Math.Max(MinWidth, width) * scale), work.Right - work.Left),
         (int)Math.Min(Math.Round(Math.Max(MinHeight, height) * scale), work.Bottom - work.Top));

    /// The usual spot above the middle, or where it was dragged, brought back just far enough to fit.
    /// All four edges are physical pixels on the destination monitor.
    internal static (int x, int y, int w, int h) Place(int width, int height, double scale, Win32.RECT work, Win32.POINT? spot)
    {
        var (w, h) = Fit(width, height, scale, work);
        int x = spot is { } at ? Math.Clamp(at.X, work.Left, work.Right - w) : work.Left + (work.Right - work.Left - w) / 2;
        int y = spot is { } p ? Math.Clamp(p.Y, work.Top, work.Bottom - h) : work.Top + (int)((work.Bottom - work.Top - h) * 0.3);
        return (x, y, w, h);
    }

    /// The left edge of a launcher at `left`, `from` wide, once it is `to` wide (physical pixels): where it is, or where it was dragged (`spot`)
    /// if only the end of the screen has held it back from there, and as far back as it needs to fit.
    internal static int Left(int left, int from, int to, Win32.RECT work, int? spot)
    {
        int own = spot is { } at && left == Math.Clamp(at, work.Left, Math.Max(work.Left, work.Right - from)) ? at : left;
        return Math.Clamp(own, work.Left, work.Right - to);
    }
}
