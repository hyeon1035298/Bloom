using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace Bloom.Ui;

/// The caption of a normal window that has Windows' title bar in the default style and its own in 이슬 (the settings
/// and AI chat windows): the window buttons (Lights, placed by the window at its top left), the green one's snap
/// layouts (SnapMaxButton), the window's ground and page surfaces, the content kept on the screen while maximized.
/// Apply follows a switch of style while the window is open; the window calls Paint and Frame on a theme change.
internal sealed class DewWindowChrome
{
    private readonly Window window;
    private readonly double caption;

    /// The window buttons; shown in 이슬 only.
    public TrafficLights Lights { get; }

    /// The green button's hit test (HTMAXBUTTON).
    public SnapMaxButton Snap { get; }

    /// The window's whole content: the ground (the sidebar's colour), and the margin that keeps it on a maximized screen.
    public required Panel Root { get; init; }

    /// The page beside the sidebar: 이슬's plate.
    public required Panel Page { get; init; }

    /// `caption`: the band at the window's top (dips, at Bloom's scale 1) that drags it in 이슬.
    public DewWindowChrome(Window window, double caption)
    {
        this.window = window;
        this.caption = caption;
        Lights = new TrafficLights(window, ToggleMaximize);
        Snap = new SnapMaxButton(window, () => UiStyle.Dew ? Lights.Zoom : null, ToggleMaximize, Lights.ZoomHover);
        window.SourceInitialized += (_, _) => Frame();
        window.StateChanged += (_, _) => Fit();
        window.SizeChanged += (_, _) => Fit();
        Theme.ScaleChanged += OnScale;
        window.Closed += (_, _) => Theme.ScaleChanged -= OnScale;
    }

    /// The style now: the window buttons, the surfaces, the caption.
    public void Apply()
    {
        Lights.Visibility = UiStyle.Dew ? Visibility.Visible : Visibility.Collapsed;
        Paint();
        Frame();
        Fit();
    }

    /// The surfaces in the theme and style shown.
    public void Paint()
    {
        bool dew = UiStyle.Dew;
        var tones = DewTones.Now;
        Root.Background = window.Background = dew ? tones.Ground : Theme.P.Solid;
        Page.Background = dew ? tones.Plate : null;
    }

    /// Windows' title bar in the window's colour, or 이슬's own caption, and the green button's hit test hooked again
    /// after WindowChrome's (the last hook is asked first).
    public void Frame()
    {
        Shots.SolidCaption(window);
        if (!UiStyle.Dew)
        {
            OwnCaption.Take(window);
            Snap.Detach();
            return;
        }
        OwnCaption.Put(window, caption, DewTones.Now.Edge);
        // once the handlers running now are done: WindowChrome may hook the window only in its own SourceInitialized
        if (new WindowInteropHelper(window).Handle != IntPtr.Zero) window.Dispatcher.BeginInvoke(() => Snap.Attach());
    }

    /// 설정 > 일반 > 크기: 이슬's caption band grows with the content.
    private void OnScale(double from, double to)
    {
        if (UiStyle.Dew) Frame();
    }

    /// 이슬, maximized: the content keeps inside the screen (its own caption leaves Windows' edges past it).
    private void Fit()
    {
        var spill = UiStyle.Dew ? OwnCaption.Spill(window) : new Thickness();
        if (Root.Margin != spill) Root.Margin = spill;
    }

    private void ToggleMaximize() => window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
}
