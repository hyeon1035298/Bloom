using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Shell;
using Bloom.Search;

namespace Bloom.Ui;

/// The earlier conversations of the launcher's quick AI, out of the way until asked for: a small tab on the page's left
/// edge (Launcher.PastEdge.cs) with a dot while one of them waits for an answer. Pressed, it grows into a panel with a
/// row for each (EdgeShape). The rows are ResultItems, run and acted on by the launcher as any list's
/// (Launcher.PastChats.cs).
internal sealed class PastChats : Grid
{
    /// The room over the panel's header, under it, and under the last row.
    private const double Above = 20, HeadBelow = 8, Below = 26;

    private static double RowHigh => Row.ListHeight;

    /// Between the conversations and what follows them.
    private const double GroupGap = 10;

    /// The growth (Grow) and the shrinking back, and the fades of what is on the tab and on the panel (the panel's words
    /// come once there is room for them).
    private const int GrowMs = 360, ShrinkMs = 240, TabFadeMs = 160, RowsFadeMs = 200, RowsAfterMs = 120;

    private readonly EdgeShape shape = new();
    private readonly StackPanel tab = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
    private readonly Ellipse dot = new() { Width = 7, Height = 7, Fill = Theme.P.DockDot, Margin = new Thickness(0, 9, 0, 0) };
    private readonly StackPanel panel = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
    private readonly RectangleGeometry cut = new();
    private readonly List<Row> rows = new();
    private readonly Action<ResultItem> run, more;
    private readonly Action toggle, all;
    private int sel = -1;

    /// Counts the growths and shrinks: one that was replaced still tells when its time is over.
    private int turn;

    /// `run` a row's item; `more`: its actions (the right button); `toggle` opens or closes the panel; `all`: every
    /// conversation in a view of its own.
    public PastChats(Action<ResultItem> run, Action<ResultItem> more, Action toggle, Action all)
    {
        (this.run, this.more, this.toggle, this.all) = (run, more, toggle, all);
        HorizontalAlignment = HorizontalAlignment.Left;
        LayOut();
        tab.Children.Add(Theme.Glyph(G.History, 16, Theme.P.Text));
        tab.Children.Add(dot);
        panel.Clip = cut;
        shape.Cursor = Cursors.Hand;
        WindowChrome.SetIsHitTestVisibleInChrome(shape, true);
        shape.ToolTip = Tip;
        shape.Reshaped = Cut;
        shape.MouseEnter += (_, _) => shape.Lit = !IsOpen;
        shape.MouseLeave += (_, _) => shape.Lit = false;
        shape.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (!IsOpen) toggle();
        };
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible && !IsOpen) Close(now: true); // out of sight on its way back to the tab
        };
        Children.Add(shape);
        Children.Add(tab);
        Children.Add(panel);
    }

    internal static string Tip => Tr("이전 대화 (Ctrl+L)", "Past Chats (Ctrl+L)");

    public bool IsOpen { get; private set; }

    /// What it is drawn as, tab and panel.
    public EdgeShape Shape => shape;

    private InvokeBorder? headerButton;

    /// A composer can grow past the edge tab. In that layout the header opens this same panel instead.
    public void SetHeaderButton(InvokeBorder? button)
    {
        headerButton = button;
        if (button is not null) button.IsHitTestVisible = !IsOpen;
        tab.Visibility = button is null ? Visibility.Visible : Visibility.Collapsed;
        if (!IsOpen) shape.Visibility = tab.Visibility;
    }

    /// A conversation not shown waits for an answer: the tab's dot.
    public bool Waiting
    {
        set
        {
            dot.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            if (headerButton is not { Child: TextBlock icon } button) return;
            icon.Foreground = value ? TaskTone.WaitingInk : Theme.P.TextDim;
            AutomationProperties.SetItemStatus(button, value ? TaskTone.Reply : "");
        }
    }

    /// The chosen row and its item.
    public Row? Chosen => sel >= 0 && sel < rows.Count ? rows[sel] : null;

    /// How many rows fit a body `room` high.
    public static int Fits(double room) => (int)((room - (2 * (EdgeShape.Cove + EdgeShape.Rise)) - Around) / RowHigh);

    private static double Around => Above + LauncherSpace.HeadHeight + HeadBelow + GroupGap + Below;

    /// The tab's and the panel's widths, and the tab's height while it is closed, in the style in use.
    private void LayOut()
    {
        tab.Width = EdgeShape.TabWidth;
        panel.Width = Width = EdgeShape.PanelWidth;
        VerticalAlignment = VerticalAlignment.Center;
        if (!IsOpen) Height = ClosedHeight;
    }

    private static double ClosedHeight => EdgeShape.Room(EdgeShape.TabHeight);

    /// The panel with `sections`' rows, the first section's title over them; opened, or while it is open its rows anew
    /// (one was deleted), the choice kept in its place.
    public void Open(List<Bloom.Search.Section> sections)
    {
        bool grow = !IsOpen;
        int keep = grow ? 0 : sel;
        Fill(sections);
        Choose(Math.Min(keep, rows.Count - 1));
        double height = Around + rows.Count * RowHigh;
        shape.PanelHeight = panel.Height = height;
        panel.Margin = new Thickness(0, 0, 0, 2 * EdgeShape.Rise); // its middle over the tab's, as the shape's
        Height = EdgeShape.Room(height);
        if (!grow)
        {
            shape.InvalidateVisual();
            return;
        }
        IsOpen = true;
        WindowChrome.SetIsHitTestVisibleInChrome(shape, false);
        shape.Visibility = Visibility.Visible;
        if (headerButton is not null) headerButton.IsHitTestVisible = false; // the outside press closes the panel
        shape.Lit = false;
        shape.ToolTip = null;
        shape.Cursor = null;
        panel.Visibility = Visibility.Visible;
        Grow(1, GrowMs);
        Fade(tab, 0, TabFadeMs, 0);
        Fade(panel, 1, RowsFadeMs, RowsAfterMs, from: 0);
    }

    /// Back to the tab; `now` with nothing moving (the window or the view goes), also when it is on its way there.
    public void Close(bool now)
    {
        if (!IsOpen && !(now && panel.Visibility == Visibility.Visible)) return;
        IsOpen = false;
        WindowChrome.SetIsHitTestVisibleInChrome(shape, true);
        if (headerButton is not null) headerButton.IsHitTestVisible = true;
        sel = -1;
        shape.ToolTip = Tip;
        shape.Cursor = Cursors.Hand;
        Grow(0, now ? 0 : ShrinkMs, () =>
        {
            shape.Visibility = tab.Visibility;
            panel.Visibility = Visibility.Collapsed;
            panel.Children.Clear();
            rows.Clear();
            Height = ClosedHeight;
        });
        Fade(tab, 1, now ? 0 : TabFadeMs, now ? 0 : RowsAfterMs);
        Fade(panel, 0, now ? 0 : TabFadeMs, 0);
    }

    /// Another theme or style: drawn again in its colours, measures and corners.
    public void Repaint()
    {
        LayOut();
        shape.Repaint();
    }

    private void Fill(List<Bloom.Search.Section> sections)
    {
        panel.Children.Clear();
        rows.Clear();
        foreach (var section in sections)
        {
            if (panel.Children.Count == 0)
            {
                var head = Section2.Header(section.Title ?? "", null, open: all, extra: Closer());
                head.Margin = new Thickness(LauncherSpace.Side, Above, LauncherSpace.Side, HeadBelow);
                panel.Children.Add(head);
            }
            else panel.Children.Add(new Border { Height = GroupGap });
            foreach (var item in section.Items)
            {
                var row = Row.Compact(item, true);
                row.ToolTip = item.Subtitle; // what the narrow row leaves out
                row.Clicked = () => run(item);
                row.RightClicked = () =>
                {
                    Choose(rows.IndexOf(row));
                    more(item);
                };
                rows.Add(row);
                panel.Children.Add(row);
            }
        }
    }

    /// ‹ at the header's end: the panel goes back into the edge.
    private SmoothBorder Closer()
    {
        const double area = 28, glyph = 12;
        var b = new SmoothBorder
        {
            Width = area,
            Height = area,
            Child = Theme.Glyph(G.Left, glyph, Theme.P.TextFaint), // where the panel goes
            CornerRadius = Radii.Control(area),
            Background = Brushes.Transparent,
            Margin = new Thickness(0, 0, -(area - glyph) / 2, 0), // the icon ends on the side line, not its press area
            Cursor = Cursors.Hand,
            ToolTip = Tr("접기 (Esc)", "Collapse (Esc)"),
        };
        b.MouseEnter += (_, _) => b.Background = Theme.P.Hover;
        b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
        b.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            toggle();
        };
        return b;
    }

    // ── the choice ──────────────────────────────────────────────────────────────────────────────
    /// ↑ ↓ among the rows, as in the launcher's lists.
    public void Move(int delta)
    {
        if (Launcher.NextStop(sel, -1, delta, rows.Count) is { } to) Choose(to);
    }

    public void Choose(int at)
    {
        sel = at;
        for (int i = 0; i < rows.Count; i++) rows[i].Selected = i == at;
    }

    /// While Alt is held, each row's digit at its end.
    public void ShowNumbers(bool on)
    {
        for (int i = 0; i < rows.Count; i++) rows[i].ShowNumber(on && IsOpen && i < 9 ? i + 1 : null);
    }

    /// Alt+digit: that row (1 the first), run; a digit with no row does nothing.
    public void RunNumber(int digit)
    {
        if (digit <= rows.Count && rows[digit - 1].Item is { } item) run(item);
    }

    // ── the growth ──────────────────────────────────────────────────────────────────────────────
    /// `done` once it is there, unless another one replaced it on its way.
    private void Grow(double to, int ms, Action? done = null)
    {
        int mine = ++turn;
        double from = shape.Grown;
        shape.BeginAnimation(EdgeShape.GrownProperty, null);
        shape.Grown = to; // where it stays once the animation is over and gone
        Cut();
        if (ms == 0 || !Motion.Moves || from == to)
        {
            done?.Invoke();
            return;
        }
        var grow = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(ms), FillBehavior = FillBehavior.Stop };
        grow.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromPercent(0)));
        grow.KeyFrames.Add(new SplineDoubleKeyFrame(to, KeyTime.FromPercent(1), new KeySpline(0.2, 0.85, 0.25, 1)));
        if (done is not null)
            grow.Completed += (_, _) =>
            {
                if (mine == turn) done();
            };
        shape.BeginAnimation(EdgeShape.GrownProperty, Motion.Paced(grow));
    }

    /// `el` to `to` in `ms` after a wait, leaving no animation behind it.
    internal static void Fade(UIElement el, double to, int ms, int wait, double? from = null, Action? done = null)
    {
        double start = from ?? el.Opacity;
        el.BeginAnimation(OpacityProperty, null);
        el.Opacity = to;
        if (ms == 0 || !Motion.Fades || start == to)
        {
            done?.Invoke();
            return;
        }
        var fade = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(wait + ms), FillBehavior = FillBehavior.Stop };
        fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(start, KeyTime.FromPercent(0)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(start, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(wait))));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(wait + ms))));
        if (done is not null) fade.Completed += (_, _) => done();
        el.BeginAnimation(OpacityProperty, Motion.Paced(fade));
    }

    /// The panel's words cut to the shape as far as it has grown.
    private void Cut()
    {
        if (double.IsNaN(panel.Height)) return; // never opened yet
        var body = shape.Body;
        double middle = panel.Height / 2 + EdgeShape.Rise * (1 - shape.Grown); // the shape's, up from the tab's to the panel's own
        cut.Rect = new Rect(0, middle - body.Height / 2, body.Width, body.Height);
    }
}
