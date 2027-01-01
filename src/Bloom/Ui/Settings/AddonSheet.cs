using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;

namespace Bloom.Ui;

/// The directory stays mounted, including its search and scroll, while an add-on is inspected.
internal sealed class AddonSheet : Grid
{
    public string Id { get; }
    public FrameworkElement Source { get; }
    public object? Revision { get; set; }
    public StackPanel Header { get; } = new();
    public InvokeBorder CloseButton { get; }
    private readonly StackPanel card = new();
    private readonly MotionTrack show = new(), change = new();
    private readonly ScaleTransform scale = new();
    private AddonDisclosure? disclosure;
    private double fraction;
    private bool expanded;

    public AddonSheet(string id, string title, FrameworkElement source, Action close)
    {
        Id = id;
        Source = source;
        var p = Theme.P;
        Background = new SolidColorBrush(Color.FromArgb(p.Dark ? (byte)128 : (byte)60, 17, 18, 20));
        AutomationProperties.SetName(this, title);
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
        KeyboardNavigation.SetControlTabNavigation(this, KeyboardNavigationMode.Cycle);
        KeyboardNavigation.SetDirectionalNavigation(this, KeyboardNavigationMode.Contained);
        WindowChrome.SetIsHitTestVisibleInChrome(this, true);
        CloseButton = Icon(Bloom.Search.G.Close, Tr("닫기", "Close"), close);
        var scroll = new ScrollViewer
        {
            Focusable = false,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = card,
        };
        var panel = new SmoothBorder
        {
            MaxWidth = 460,
            Margin = new Thickness(20),
            VerticalAlignment = VerticalAlignment.Center,
            Background = p.Solid,
            OuterLine = p.Line,
            CornerRadius = new CornerRadius(12),
            Child = scroll,
            RenderTransform = scale,
            RenderTransformOrigin = new Point(.5, .5),
        };
        var row = new DockPanel();
        CloseButton.Margin = new Thickness(0, 0, 10, 0);
        DockPanel.SetDock(CloseButton, Dock.Right);
        row.Children.Add(CloseButton);
        row.Children.Add(Header);
        card.Children.Add(row);
        Children.Add(panel);
        bool outside = false;
        PreviewMouseLeftButtonDown += (_, e) => outside = ReferenceEquals(e.OriginalSource, this);
        MouseLeftButtonUp += (_, e) =>
        {
            if (!outside || !ReferenceEquals(e.OriginalSource, this)) return;
            e.Handled = true;
            close();
        };
        Unloaded += (_, _) => { show.Stop(); change.Stop(); };
    }

    internal static InvokeBorder Icon(char glyph, string title, Action run)
    {
        var button = new InvokeBorder(run)
        {
            Width = 28,
            Height = 28,
            VerticalAlignment = VerticalAlignment.Center,
            Child = Theme.Glyph(glyph, 14, Theme.P.TextDim),
            CornerRadius = Radii.Row,
            ToolTip = title,
        };
        AutomationProperties.SetName(button, title);
        button.TakeKeyboard();
        button.TakePointer(plane: true);
        return button;
    }

    public void Enter()
    {
        show.Play(this, Motion.EnterMs, t =>
        {
            Opacity = Motion.Out(t);
            scale.ScaleX = scale.ScaleY = Motion.Moves ? .96 + .04 * Opacity : 1;
        }, fade: true);
    }

    /// Replacing a status or a download must not restart the opening animation.
    public void SetBody(UIElement content, bool enabled)
    {
        bool first = disclosure is null;
        if (disclosure is null)
        {
            disclosure = new AddonDisclosure(null, content);
            card.Children.Add(disclosure);
        }
        else disclosure.Child = content;
        disclosure.IsEnabled = enabled;
        disclosure.IsHitTestVisible = enabled;
        if (first)
        {
            expanded = enabled;
            disclosure.Show(fraction = enabled ? 1 : 0);
        }
        if (expanded == enabled) return;
        expanded = enabled;
        double from = fraction, to = enabled ? 1 : 0;
        change.Play(this, Motion.EnterMs * Math.Abs(to - from), t =>
            disclosure.Show(fraction = from + (to - from) * Motion.Out(t)));
    }
}
