using System;
using System.Windows;
using Bloom.Native;

namespace Bloom.Ui;

/// How far the glass's shadows reach past a glass window, and the rectangle its glass's own window (OwnGlass) then takes:
/// the window grown by that reach on each side, but never past the work area of its monitor on a side where the window
/// itself stays inside it (a window snapped to the left half casts nothing onto the monitor beside it, nor under the
/// taskbar). A window already past the work area keeps the part of it that is.
internal static class DewReach
{
    /// Composition's blur radius for the frames' CSS blur. CSS blurs a shadow with a standard deviation of half its blur;
    /// composition's shadow measured as a third of its radius (the launcher's shadow against the backdrop without it).
    public const float BlurPerCss = 1.5f;

    /// The reach of every kind of shadow in both themes, in physical pixels at `scale`: the same whatever the window's
    /// state, so becoming active or inactive never resizes the glass's window.
    public static Thickness Of(float scale)
    {
        float side = 2, up = 2, down = 2;
        foreach (var look in new[] { DewLook.Dark, DewLook.Light })
            foreach (var s in (DewShadow[])[.. look.Active, .. look.Idle, .. look.Capsule])
            {
                float blur = s.Blur * BlurPerCss;
                side = MathF.Max(side, blur);
                up = MathF.Max(up, blur - s.OffsetY);
                down = MathF.Max(down, blur + s.OffsetY);
            }
        return new Thickness(MathF.Ceiling(side * scale), MathF.Ceiling(up * scale), MathF.Ceiling(side * scale), MathF.Ceiling(down * scale));
    }

    /// The glass's window round `window` (screen px): grown by `reach`, held inside `work` on each side the window does
    /// not already cross. A frame painted wholly off-screen (including its shadow) needs the same glass origin
    /// as a free window. Moving the glass pieces on the first reveal can otherwise expose two unpainted edges.
    public static Win32.RECT Around(Win32.RECT window, Thickness reach, Win32.RECT work)
    {
        var full = new Win32.RECT
        {
            Left = window.Left - (int)reach.Left,
            Top = window.Top - (int)reach.Top,
            Right = window.Right + (int)reach.Right,
            Bottom = window.Bottom + (int)reach.Bottom,
        };
        if (full.Right <= work.Left || full.Bottom <= work.Top || full.Left >= work.Right || full.Top >= work.Bottom)
            return full;
        return new Win32.RECT
        {
            Left = Math.Max(full.Left, Math.Min(work.Left, window.Left)),
            Top = Math.Max(full.Top, Math.Min(work.Top, window.Top)),
            Right = Math.Min(full.Right, Math.Max(work.Right, window.Right)),
            Bottom = Math.Min(full.Bottom, Math.Max(work.Bottom, window.Bottom)),
        };
    }
}
