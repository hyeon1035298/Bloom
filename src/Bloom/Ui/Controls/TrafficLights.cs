using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Shell;

namespace Bloom.Ui;

/// 이슬's window buttons at the top left of the settings and AI chat windows: close (red), minimize (yellow) and
/// maximize (green), 12 px circles 8 px apart with a dark rim, a shade low inside and a light high inside (the approved
/// frame's `.lights`). Their marks show while the mouse is over the group; a window in the background shows them gray.
/// Each sits in a 20 px square that takes its click, so the squares touch and the gaps between the circles click too.
/// The green one takes no WPF click: Windows' hit test calls it a maximize button (SnapMaxButton), which brings Windows
/// 11's snap layouts over it. They are buttons to UI Automation (named, invokable) and, like Windows' own caption
/// buttons, not tab stops: the keys stay Windows' (Alt+F4, Win+↑↓, Alt+Space).
internal sealed class TrafficLights : StackPanel
{
    /// A light's diameter and the gap between two, and the square that takes a light's click.
    public const double Light = 12, Gap = 8, Cell = Light + Gap;

    /// QA: draw them as in the window in front (pictures are taken of windows that are not).
    internal static bool LitForQa;

    public Button Close { get; }
    public Button Minimize { get; }
    public Button Zoom { get; }

    private readonly Window window;
    private readonly (Ellipse body, Path mark, Hue hue)[] lights;
    private bool over, overZoom;

    /// A light's colours: its gradient's two stops (lit) and its mark's ink.
    private readonly record struct Hue(Color Inner, Color Outer, Color Ink);

    private static readonly Hue Red = new(Color.FromRgb(0xFF, 0x7B, 0x72), Color.FromRgb(0xF0, 0x47, 0x3D), Color.FromArgb(0xD9, 0x6E, 0x14, 0x10));
    private static readonly Hue Yellow = new(Color.FromRgb(0xFF, 0xD1, 0x5C), Color.FromRgb(0xF0, 0xAD, 0x1C), Color.FromArgb(0xD9, 0x7A, 0x4A, 0x00));
    private static readonly Hue Green = new(Color.FromRgb(0x4F, 0xDC, 0x6A), Color.FromRgb(0x22, 0xB4, 0x3C), Color.FromArgb(0xD9, 0x0E, 0x5A, 0x1C));

    // a window in the background: the three alike, a gray a step off the theme's ground
    private static readonly Hue DarkIdle = new(Color.FromRgb(0x5A, 0x5A, 0x61), Color.FromRgb(0x48, 0x48, 0x4E), default);
    private static readonly Hue LightIdle = new(Color.FromRgb(0xD6, 0xD6, 0xDB), Color.FromRgb(0xC4, 0xC4, 0xCA), default);

    // the rim (inset half a pixel), the shade inside its lower edge, the light inside its top
    private static readonly Brush Rim = Frozen(new SolidColorBrush(Color.FromArgb(0x40, 4, 4, 8)));
    private static readonly Brush Shade = Frozen(new LinearGradientBrush(new GradientStopCollection
    {
        new(Color.FromArgb(0, 4, 4, 8), 0.55),
        new(Color.FromArgb(0x1F, 4, 4, 8), 1),
    }, new Point(0, 0), new Point(0, 1)));
    private static readonly Brush Shine = Frozen(new SolidColorBrush(Color.FromArgb(0x8C, Palette.OffWhite.R, Palette.OffWhite.G, Palette.OffWhite.B)));

    // the marks, in the light's 12 px box: ×, −, +
    private static readonly Geometry CloseMark = Geometry.Parse("M4,4 L8,8 M8,4 L4,8");
    private static readonly Geometry MinimizeMark = Geometry.Parse("M3.5,6 L8.5,6");
    private static readonly Geometry ZoomMark = Geometry.Parse("M6,3.5 L6,8.5 M3.5,6 L8.5,6");

    /// `zoom`: maximize or restore (what the green one does when invoked through UI Automation; a mouse click on it
    /// comes through SnapMaxButton).
    public TrafficLights(Window window, Action zoom)
    {
        this.window = window;
        Orientation = Orientation.Horizontal;
        VerticalAlignment = VerticalAlignment.Top;
        HorizontalAlignment = HorizontalAlignment.Left;
        Close = Make(Red, CloseMark, Tr("닫기", "Close"), window.Close, out var close);
        Minimize = Make(Yellow, MinimizeMark, Tr("최소화", "Minimize"), () => window.WindowState = WindowState.Minimized, out var minimize);
        Zoom = Make(Green, ZoomMark, Tr("최대화", "Maximize"), zoom, out var max);
        lights = [close, minimize, max];
        MouseEnter += (_, _) => Hover(true);
        MouseLeave += (_, _) => Hover(false);
        window.Activated += OnLook;
        window.Deactivated += OnLook;
        window.StateChanged += OnState;
        Theme.Changed += Paint;
        window.Closed += (_, _) =>
        {
            window.Activated -= OnLook;
            window.Deactivated -= OnLook;
            window.StateChanged -= OnState;
            Theme.Changed -= Paint;
        };
        OnState(null, EventArgs.Empty);
        Paint();
    }

    /// The mouse is over the green one (Windows' non-client messages, through SnapMaxButton).
    public void ZoomHover(bool on)
    {
        overZoom = on;
        Paint();
    }

    private void Hover(bool on)
    {
        over = on;
        Paint();
    }

    private void OnLook(object? sender, EventArgs e) => Paint();

    /// The green one's name says what it does now.
    private void OnState(object? sender, EventArgs e)
    {
        string name = window.WindowState == WindowState.Maximized ? Tr("이전 크기로", "Restore") : Tr("최대화", "Maximize");
        AutomationProperties.SetName(Zoom, name);
        Zoom.ToolTip = name;
    }

    private void Paint()
    {
        bool hovered = over || overZoom;
        bool lit = hovered || window.IsActive || LitForQa;
        var idle = Theme.P.Dark ? DarkIdle : LightIdle;
        foreach (var (body, mark, hue) in lights)
        {
            var h = lit ? hue : idle;
            body.Fill = Fill(h);
            mark.Visibility = hovered ? Visibility.Visible : Visibility.Hidden;
        }
    }

    /// A light's gradient: brightest a little below its middle, darker to its edge (`radial-gradient(circle at 50% 70%)`,
    /// out to the farthest corner of its box).
    private static Brush Fill(Hue h) => Frozen(new RadialGradientBrush(h.Inner, h.Outer)
    {
        Center = new Point(0.5, 0.7),
        GradientOrigin = new Point(0.5, 0.7),
        RadiusX = 0.86,
        RadiusY = 0.86,
    });

    private Button Make(Hue hue, Geometry markShape, string name, Action click, out (Ellipse, Path, Hue) light)
    {
        var body = new Ellipse { Width = Light, Height = Light };
        var mark = new Path
        {
            Data = markShape,
            Stroke = Frozen(new SolidColorBrush(hue.Ink)),
            StrokeThickness = 1.1,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Visibility = Visibility.Hidden,
        };
        var face = new Grid { Width = Light, Height = Light, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        face.Children.Add(body);
        face.Children.Add(new Ellipse { Fill = Shade });
        face.Children.Add(new Ellipse { Width = 6, Height = 3.5, Fill = Shine, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(3, 1.5, 0, 0) });
        face.Children.Add(new Ellipse { Stroke = Rim, StrokeThickness = 0.5, Margin = new Thickness(0.25) });
        face.Children.Add(mark);
        var cell = new Grid { Width = Cell, Height = Cell, Background = Brushes.Transparent };
        cell.Children.Add(face);
        var b = new Button
        {
            Content = cell,
            Template = Bare,
            Focusable = false,
            IsTabStop = false,
            ToolTip = name,
        };
        AutomationProperties.SetName(b, name);
        WindowChrome.SetIsHitTestVisibleInChrome(b, true);
        b.Click += (_, _) => click();
        Children.Add(b);
        light = (body, mark, hue);
        return b;
    }

    /// A button that draws only its content.
    private static readonly ControlTemplate Bare = new(typeof(Button)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) };

    private static T Frozen<T>(T f) where T : Freezable
    {
        f.Freeze();
        return f;
    }
}
