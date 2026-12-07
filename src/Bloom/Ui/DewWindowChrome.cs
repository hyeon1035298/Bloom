using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Bloom.Ui;

/// The caption of a normal window that draws its own in both styles (the settings and AI chat windows): the window's
/// shape and glass (DewWindowShape: drawn to its edges, its top band the handle to drag it by, maximized inside the
/// work area), the window buttons (이슬's Lights at the window's top left, the default style's Buttons at its top
/// right, each placed by the window), the maximize button's snap layouts (SnapMaxButton) and the window's ground and
/// page surfaces. Apply follows a switch of style or theme while the window is open.
internal sealed class DewWindowChrome
{
    private readonly Window window;
    private readonly DewWindowShape shape;

    /// The window buttons; shown in 이슬 only.
    public TrafficLights Lights { get; }

    /// The default style's window buttons; shown in the default style only.
    public WindowButtons Buttons { get; }

    /// The maximize button's hit test (HTMAXBUTTON): 이슬's green light or the default style's maximize button.
    public SnapMaxButton Snap { get; }

    /// The window's whole content: the ground (the sidebar's colour), and the margin that keeps it on a maximized screen.
    public Panel Root { get; }

    /// The page beside the sidebar: 이슬's plate.
    public required Panel Page { get; init; }

    /// 이슬 over the glass: the page's plate, an element of its own under the page so that it stops the rim's width
    /// short of the window's top, right and bottom edges. The glass's window underneath draws the rim there, and a
    /// plate to the edge covered it (the dark theme's top light at about .14 over the page, .24 over the sidebar). A
    /// plain Border: its corners are circular, as the glass's are. Put in beside the page the first time 이슬's glass
    /// shows.
    private readonly Border plate = new() { IsHitTestVisible = false, UseLayoutRounding = false, Visibility = Visibility.Collapsed };

    /// `caption`: the band at the window's top (dips, at Bloom's scale 1) that drags it, in the style shown.
    public DewWindowChrome(Window window, Panel root, Func<double> caption)
    {
        this.window = window;
        Root = root;
        shape = new DewWindowShape(window, root, caption);
        Lights = new TrafficLights(window, ToggleMaximize);
        Buttons = new WindowButtons(window, ToggleMaximize);
        Snap = new SnapMaxButton(window, () => UiStyle.Dew ? Lights.Zoom : Buttons.Zoom, ToggleMaximize, on =>
        {
            if (UiStyle.Dew) Lights.ZoomHover(on);
            else Buttons.ZoomHover(on);
        });
        window.SourceInitialized += (_, _) =>
        {
            Frame();
            Paint();
        };
        window.StateChanged += (_, _) => FitPlate();
        window.DpiChanged += (_, _) => FitPlate();
        Action<double, double> scaled = (_, _) => FitPlate();
        Theme.ScaleChanged += scaled;
        window.Closed += (_, _) => Theme.ScaleChanged -= scaled;
    }

    /// The style and theme now: the window buttons, the caption and glass, the surfaces.
    public void Apply()
    {
        Lights.Visibility = UiStyle.Dew ? Visibility.Visible : Visibility.Collapsed;
        Buttons.Visibility = UiStyle.Dew ? Visibility.Collapsed : Visibility.Visible;
        Frame();
        Paint();
    }

    /// The surfaces in the theme and style shown: over the glass the ground is the glass itself, and in 이슬 the page
    /// its see-through plate; where the window paints its own ground (a QA picture, a broken glass) both are opaque.
    private void Paint()
    {
        bool glass = shape.Fill == DewFill.None;
        if (!UiStyle.Dew)
        {
            Root.Background = window.Background = glass ? Brushes.Transparent : Theme.P.Solid;
            Page.Background = null;
            LayPlate(null);
            return;
        }
        var tones = DewTones.Now;
        Root.Background = window.Background = glass ? Brushes.Transparent : tones.Ground;
        bool under = LayPlate(glass ? tones.PlateOver : null);
        // still something to hit where the plate draws for it (the page's empty places take the mouse as before)
        Page.Background = under ? Brushes.Transparent : glass ? tones.PlateOver : tones.Plate;
    }

    /// The plate under the page in `fill`, or none (null: the page paints itself); whether it is shown.
    private bool LayPlate(Brush? fill)
    {
        if (fill is null)
        {
            plate.Visibility = Visibility.Collapsed;
            return false;
        }
        if (plate.Parent is null)
        {
            if (Page.Parent is not Panel host) return false;
            Grid.SetColumn(plate, Grid.GetColumn(Page));
            Grid.SetRow(plate, Grid.GetRow(Page));
            Grid.SetColumnSpan(plate, Grid.GetColumnSpan(Page));
            Grid.SetRowSpan(plate, Grid.GetRowSpan(Page));
            host.Children.Insert(host.Children.IndexOf(Page), plate);
        }
        plate.Background = fill;
        plate.Visibility = Visibility.Visible;
        FitPlate();
        return true;
    }

    /// The plate inside the window's top, right and bottom edges by the rim's width (whole physical pixels at the
    /// window's scale: DewLook.LineWidth), its right corners the window's less that; to the edges and square while
    /// the window is maximized (the rim is off the screen then).
    private void FitPlate()
    {
        if (plate.Visibility != Visibility.Visible) return;
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        bool whole = hwnd == IntPtr.Zero || window.WindowState == WindowState.Maximized;
        float scale = whole ? 1 : DewGlass.Scale(hwnd);
        double rim = whole ? 0 : DewLook.LineWidth(scale) / scale; // dip
        double corner = whole ? 0 : Radii.DewWindow - rim;
        plate.Margin = new Thickness(0, rim, rim, rim);
        plate.CornerRadius = new CornerRadius(0, corner, corner, 0);
    }

    /// The shape and glass in the style shown, and the maximize button's hit test hooked again after the shape's and
    /// WindowChrome's (the last hook is asked first).
    private void Frame()
    {
        shape.Apply();
        // once the handlers running now are done: WindowChrome may hook the window only in its own SourceInitialized
        if (new WindowInteropHelper(window).Handle != IntPtr.Zero) window.Dispatcher.BeginInvoke(() => Snap.Attach());
    }

    private void ToggleMaximize() => window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
}
