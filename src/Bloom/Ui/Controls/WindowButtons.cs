using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui;

/// The window buttons at the top right of a window that draws its own caption: minimize, maximize or restore, close, as
/// the glass windows' head buttons (GlassFrame.HeadButton) but larger, side by side. The maximize button takes no WPF
/// click: Windows' hit test calls it a maximize button (SnapMaxButton), which brings Windows 11's snap layouts over it, and
/// its glyph and tooltip say what it does now. The close button has a key in every window that shows it (CloseKey).
internal sealed class WindowButtons : StackPanel
{
    // the buttons' glyphs (Segoe Fluent Icons); the close one is as large as the maximize one, unlike G.Close
    private const char MinimizeGlyph = '\uE921', MaximizeGlyph = '\uE922', RestoreGlyph = '\uE923', CloseGlyph = '\uE8BB';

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
        Close = GlassFrame.HeadButton(CloseGlyph, CloseKey.Tip, window.Close);
        AutomationProperties.SetName(Close, Tr("닫기", "Close"));
        AutomationProperties.SetAcceleratorKey(Close, CloseKey.Combo);
        foreach (var b in new[] { Minimize, Zoom, Close })
        {
            b.Width = Wide;
            b.Height = Tall;
            b.Role = () => Radii.Control(Tall);
            b.Margin = default;
            Children.Add(b);
        }
        CloseKey.On(window);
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

    /// One of the buttons.
    public const double Wide = 38, Tall = 32;

    /// The mouse is over the maximize button (Windows' non-client messages, through SnapMaxButton).
    public void ZoomHover(bool on) => Zoom.Background = on ? Theme.P.Hover : Brushes.Transparent;

    private void OnState(object? sender, EventArgs e)
    {
        bool max = window.WindowState == WindowState.Maximized;
        ((TextBlock)Zoom.Child).Text = (max ? RestoreGlyph : MaximizeGlyph).ToString();
        Zoom.ToolTip = max ? Tr("이전 크기로", "Restore Size") : Tr("최대화", "Maximize");
    }
}
