using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui;

/// The sidebar outlives its entries: those of `List` scroll where the window is too low for them, those of `Foot` stay
/// under them at its end. The selection is drawn under all of them, including section titles, so it glides from any entry
/// to any other.
internal sealed class SettingsNav : DockPanel
{
    private readonly ChoicePlate plate = new();
    private readonly ScrollViewer scroll;
    private readonly EdgeFade fade;
    private SmoothBorder? chosen;
    private bool scrolled; // the list went along under the pointer: the ground goes with it at once

    /// `ListTop` over the first entry and `ListEnd` under the last of those that scroll, whose cut is at the foot's edge;
    /// `FootEnd` under the last of the foot.
    private const double ListTop = 14, ListEnd = 6, FootEnd = 12;

    public SettingsNav()
    {
        scroll = new ScrollViewer { Content = List, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Template = Launcher.ThinScroll() };
        fade = new EdgeFade(scroll);
        scroll.ScrollChanged += (_, e) =>
        {
            if (e.VerticalChange == 0) return;
            scrolled = true;
            InvalidateVisual();
        };
        SetDock(Foot, Dock.Bottom);
        Children.Add(Foot);
        Children.Add(scroll);
    }

    public StackPanel List { get; } = new() { Margin = new Thickness(0, ListTop, 0, ListEnd) };

    public StackPanel Foot { get; } = new() { Margin = new Thickness(0, 0, 0, FootEnd) };

    /// An entry put in just now has its place only once `List` is laid out, which may be after this column is drawn.
    public void Choose(SmoothBorder? item)
    {
        chosen = item;
        if (item is { ActualWidth: 0 }) item.SizeChanged += (_, _) => InvalidateVisual();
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
        if (chosen is { ActualWidth: 0 }) return; // drawn when it has its place, gliding from where the last one was
        // cut where its entry is; not on its way to the foot or from it
        bool cut = chosen is { } item && List.IsAncestorOf(item) &&
            (item.TranslatePoint(default, scroll).Y < 0 || item.TranslatePoint(new Point(0, item.ActualHeight), scroll).Y > scroll.ActualHeight);
        if (cut) dc.PushClip(new RectangleGeometry(new Rect(0, 0, ActualWidth, scroll.ActualHeight)));
        plate.Draw(dc, this, chosen, Theme.P.Selected, Motion.ByPointer && !scrolled);
        if (cut) dc.Pop();
        scrolled = false;
    }
}
