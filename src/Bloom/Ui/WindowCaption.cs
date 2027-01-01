using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Bloom.Ui;

/// The caption of a normal window that draws its own (the settings, AI chat and board windows): the window's
/// shape and glass (WindowShape: drawn to its edges, its top band the handle to drag it by, maximized inside the
/// work area), the window buttons, which each window places itself, the maximize button's snap layouts (SnapMaxButton)
/// and the window's ground. Apply follows a switch of style or theme while the window is open.
internal sealed class WindowCaption
{
    private readonly Window window;
    private readonly WindowShape shape;

    public WindowButtons Buttons { get; }

    /// The maximize button's hit test (HTMAXBUTTON).
    public SnapMaxButton Snap { get; }

    /// The window's whole content: the ground, and the margin that keeps it on a maximized screen.
    public Panel Root { get; }

    /// Whether the window shows Bloom's glass now (its ground transparent), for a window that paints surfaces of its own
    /// over it.
    public bool Glass => shape.Fill == SheetFill.None;

    /// `caption`: the band at the window's top (dips, at Bloom's scale 1) that drags it.
    public WindowCaption(Window window, Panel root, Func<double> caption)
    {
        this.window = window;
        Root = root;
        shape = new WindowShape(window, root, caption);
        Buttons = new WindowButtons(window, ToggleMaximize);
        Snap = new SnapMaxButton(window, () => Buttons.Zoom, ToggleMaximize, Buttons.ZoomHover);
        window.SourceInitialized += (_, _) => Apply();
    }

    /// The style and theme now: the caption and glass, the ground. Over the glass the ground is the glass itself; where
    /// the window paints its own (a QA picture, a broken glass) it is opaque.
    public void Apply()
    {
        shape.Apply();
        window.Background = Glass ? Brushes.Transparent : SheetPaint.Ground;
        Root.Background = SheetPaint.Surface(Glass);
        // the maximize button's hit test hooked again after the shape's and WindowChrome's (the last hook is asked first),
        // once the handlers running now are done: WindowChrome may hook the window only in its own SourceInitialized
        if (new WindowInteropHelper(window).Handle != IntPtr.Zero) window.Dispatcher.BeginInvoke(() => Snap.Attach());
    }

    /// The window goes with the mouse, from a press on what lies on the caption (WindowShape.Drag).
    public void Drag() => shape.Drag();

    private void ToggleMaximize() => window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
}
