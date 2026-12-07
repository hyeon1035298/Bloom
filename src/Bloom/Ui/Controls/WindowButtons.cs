using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Search;

namespace Bloom.Ui;

/// The default style's window buttons at the top right of a window that draws its own caption: minimize, maximize or
/// restore, close, as the glass windows' head buttons (GlassFrame.HeadButton). The maximize button takes no WPF click:
/// Windows' hit test calls it a maximize button (SnapMaxButton), which brings Windows 11's snap layouts over it, and
/// its glyph and tooltip say what it does now. A document window's head (DocWindow), and the settings and AI chat
/// windows in the default style (DewWindowChrome).
internal sealed class WindowButtons : StackPanel
{
    // the buttons' glyphs (Segoe Fluent Icons)
    private const char MinimizeGlyph = '\uE921', MaximizeGlyph = '\uE922', RestoreGlyph = '\uE923';

    public SmoothBorder Minimize { get; }
    public SmoothBorder Zoom { get; }
    public SmoothBorder Close { get; }

    private readonly Window window;

    /// `zoom`: maximize or restore (SnapMaxButton calls it for a click on the maximize button).
    public WindowButtons(Window window, Action zoom)
    {
        this.window = window;
        Orientation = Orientation.Horizontal;
        VerticalAlignment = VerticalAlignment.Center;
        Minimize = GlassFrame.HeadButton(MinimizeGlyph, Tr("최소화", "Minimize"), () => window.WindowState = WindowState.Minimized);
        Zoom = GlassFrame.HeadButton(MaximizeGlyph, Tr("최대화", "Maximize"), zoom);
        Close = GlassFrame.HeadButton(G.Close, Tr("닫기", "Close"), window.Close);
        Children.Add(Minimize);
        Children.Add(Zoom);
        Children.Add(Close);
        // a window opened maximized may raise no StateChanged: its state is read again once it is shown
        window.StateChanged += OnState;
        window.Loaded += OnState;
        window.Closed += (_, _) =>
        {
            window.StateChanged -= OnState;
            window.Loaded -= OnState;
        };
        OnState(null, EventArgs.Empty);
    }

    /// The mouse is over the maximize button (Windows' non-client messages, through SnapMaxButton).
    public void ZoomHover(bool on) => Zoom.Background = on ? Theme.P.Hover : Brushes.Transparent;

    private void OnState(object? sender, EventArgs e)
    {
        bool max = window.WindowState == WindowState.Maximized;
        ((TextBlock)Zoom.Child).Text = (max ? RestoreGlyph : MaximizeGlyph).ToString();
        Zoom.ToolTip = max ? Tr("이전 크기로", "Restore") : Tr("최대화", "Maximize");
    }
}
