using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui;

/// The sidebar outlives its entries: those of `List` scroll where the window is too low for them, those of `Foot` stay
/// under them at its end. Each selection travels behind the entries and section titles in its own coordinate space.
internal sealed class SettingsNav : DockPanel
{
    private readonly ChoicePlate plate = new();
    internal bool Moving => plate.Moving;
    private readonly EdgeFade fade;
    private SmoothBorder? chosen;
    private FrameworkElement? plateOwner;

    /// `ListTop` over the first entry and `ListEnd` under the last of those that scroll, whose cut is at the foot's edge;
    /// `FootEnd` under the last of the foot.
    private const double ListTop = 26, ListEnd = 8, FootEnd = 12;

    public SettingsNav()
    {
        List = new ScrollingList(this) { Margin = new Thickness(0, ListTop, 0, ListEnd) };
        var scroll = new ScrollViewer { Content = List, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Template = Launcher.ThinScroll() };
        fade = new EdgeFade(scroll);
        SetDock(Foot, Dock.Bottom);
        Children.Add(Foot);
        Children.Add(scroll);
    }

    public StackPanel List { get; }

    public StackPanel Foot { get; } = new() { Margin = new Thickness(0, 0, 0, FootEnd) };

    /// An entry put in just now has its place only once `List` is laid out, which may be after this column is drawn.
    public void Choose(SmoothBorder? item)
    {
        if (chosen is not null) chosen.SizeChanged -= Resized;
        chosen = item;
        if (chosen is not null) chosen.SizeChanged += Resized;
        Redraw();
    }

    private void Resized(object sender, SizeChangedEventArgs e) => Redraw();

    private void Redraw()
    {
        List.InvalidateVisual();
        InvalidateVisual();
    }

    /// The entries are in, in the style shown now. `other`: another one is chosen than before, which comes into sight.
    public void Filled(bool other)
    {
        fade.Refresh();
        if (other) chosen?.BringIntoView();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        DrawChoice(dc, this);
    }

    // ScrollGlide moves the content after the scroll offset has settled. The list's own drawing shares that
    // transform, the edge fade and the viewport clip. The foot and the taskbar editor's direct children do not.
    private sealed class ScrollingList(SettingsNav nav) : StackPanel
    {
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            nav.DrawChoice(dc, this);
        }
    }

    private void DrawChoice(DrawingContext dc, FrameworkElement owner)
    {
        if (chosen is { ActualWidth: 0 }) return;
        bool inList = chosen is not null && List.IsAncestorOf(chosen);
        if (inList != (owner == List)) return;
        plate.Draw(dc, owner, chosen, Theme.P.Selected, plateOwner == owner && Motion.ByPointer);
        plateOwner = owner;
        if (Theme.P.ContrastTheme && chosen is { ActualWidth: > 2, ActualHeight: > 2 } active && owner.IsAncestorOf(active))
        {
            var area = new Rect(active.TranslatePoint(default, owner), active.RenderSize);
            area.Inflate(-1, -1);
            dc.DrawGeometry(null, new Pen(Theme.P.Mark, 2), SmoothBorder.Shape(area, active.CornerRadius, 1));
        }
    }
}
