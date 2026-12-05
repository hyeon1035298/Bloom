using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Bloom.Ui;

/// The caption of a normal window that has Windows' title bar in the default style and its own in 이슬 (the settings
/// and AI chat windows): the window's shape and glass (DewWindowShape: drawn to its edges, its top band the handle to
/// drag it by, maximized inside the work area), the window buttons (Lights, placed by the window at its top left), the
/// green one's snap layouts (SnapMaxButton) and the window's ground and page surfaces. Apply follows a switch of style
/// or theme while the window is open.
internal sealed class DewWindowChrome
{
    private readonly Window window;
    private readonly DewWindowShape shape;

    /// The window buttons; shown in 이슬 only.
    public TrafficLights Lights { get; }

    /// The green button's hit test (HTMAXBUTTON).
    public SnapMaxButton Snap { get; }

    /// The window's whole content: the ground (the sidebar's colour), and the margin that keeps it on a maximized screen.
    public Panel Root { get; }

    /// The page beside the sidebar: 이슬's plate.
    public required Panel Page { get; init; }

    /// `caption`: the band at the window's top (dips, at Bloom's scale 1) that drags it in 이슬.
    public DewWindowChrome(Window window, Panel root, double caption)
    {
        this.window = window;
        Root = root;
        shape = new DewWindowShape(window, root, caption);
        Lights = new TrafficLights(window, ToggleMaximize);
        Snap = new SnapMaxButton(window, () => UiStyle.Dew ? Lights.Zoom : null, ToggleMaximize, Lights.ZoomHover);
        window.SourceInitialized += (_, _) =>
        {
            Frame();
            Paint();
        };
    }

    /// The style and theme now: the window buttons, the caption and glass, the surfaces.
    public void Apply()
    {
        Lights.Visibility = UiStyle.Dew ? Visibility.Visible : Visibility.Collapsed;
        Frame();
        Paint();
    }

    /// The surfaces in the theme and style shown: over 이슬's glass the ground is the glass itself and the page its
    /// see-through plate; where the window paints its own ground (a QA picture, a broken glass) both are opaque.
    private void Paint()
    {
        if (!UiStyle.Dew)
        {
            Root.Background = window.Background = Theme.P.Solid;
            Page.Background = null;
            return;
        }
        var tones = DewTones.Now;
        bool glass = shape.Fill == DewFill.None;
        Root.Background = window.Background = glass ? Brushes.Transparent : tones.Ground;
        Page.Background = glass ? tones.PlateOver : tones.Plate;
    }

    /// Windows' title bar in the window's colour, or 이슬's shape and glass, and the green button's hit test hooked
    /// again after the shape's and WindowChrome's (the last hook is asked first).
    private void Frame()
    {
        shape.Apply();
        if (!UiStyle.Dew)
        {
            Snap.Detach();
            return;
        }
        // once the handlers running now are done: WindowChrome may hook the window only in its own SourceInitialized
        if (new WindowInteropHelper(window).Handle != IntPtr.Zero) window.Dispatcher.BeginInvoke(() => Snap.Attach());
    }

    private void ToggleMaximize() => window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
}
