using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Addons;

namespace Bloom.Ui;

/// 작업표시줄 꾸미기's card, beside the taskbar: which of the two is changed, 되돌리기 and 완료 (TaskbarEditHead), what can be
/// put on and taken off (TaskbarEditShelf), and under them, set into the card, the settings of the part chosen
/// (TaskbarEditSheet). It stays where it is while they change the taskbar, and grows away from the taskbar when it has
/// more to show: over one at the bottom the settings are on top, so that the rest stays where it is. On a screen too low
/// for it the settings scroll.
internal sealed class TaskbarEditCard : TaskbarEditFloat
{
    private const double Wide = 820, Side = 18, Above = 16, Below = 10;

    /// The settings' plane: how much further out than the card's other lines it goes, as near the card's sides as the
    /// end of the card it is at, the room in it, and between it and those lines.
    private const double Outward = Side - Below, Inset = 16, Apart = 14;

    /// The least of the settings that shows on a screen too low for the card (DIP): a line of them, so that the card's own
    /// lines stay on the lowest one with Bloom at its largest.
    private const double Least = 56;

    private readonly TaskbarEdit edit;
    private readonly ScrollViewer scroll;
    // made by Build; the plane of the settings and the line there is in its place while nothing is chosen
    private TaskbarEditHead head;
    private TaskbarEditShelf shelf;
    private SmoothBorder? well;
    private TextBlock nothing;
    private bool upward; // it is over a taskbar at the bottom
    private TaskbarEditRows? rows;
    private TaskbarLayout? by; // the taskbar it was placed by, and what of it it is across from
    private Int32Rect across;
    private Rect at;

    public TaskbarEditCard(TaskbarEdit edit, Func<Key, ModifierKeys, bool> keys) : base(new Thickness(Side, Above, Side, Below), keys)
    {
        this.edit = edit;
        // the bar at the edge lies in the room the lines leave at their end
        scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Template = Launcher.ThinScroll() };
        Build();
    }

    /// It has been put somewhere since Loosen.
    public bool Placed => by is not null;

    /// One of its lists or cards is open (which hold the pointer), or something in it is held.
    public bool Busy => rows?.ListOpen == true || Mouse.Captured is not null || Mouse.LeftButton == MouseButtonState.Pressed;

    public bool ListKey(Key key) => rows?.ListKey(key) == true || shelf.ListKey(key);

    [MemberNotNull(nameof(head), nameof(shelf), nameof(well), nameof(nothing))]
    private void Build()
    {
        if (well is not null) well.Child = null; // the settings go into the new one
        head = new TaskbarEditHead(edit);
        shelf = new TaskbarEditShelf(edit, Refit);
        well = new SmoothBorder { Child = scroll, Background = Theme.P.CodeWell, Role = () => Radii.Block, Padding = new Thickness(0, 10, 0, 4) };
        nothing = Theme.T("", Row.HomeRest, Theme.P.TextFaint);
        Arrange();
        Turn();
    }

    /// The lines from the top down.
    private void Arrange()
    {
        foreach (UIElement line in new UIElement[] { head, shelf, well!, nothing }) (VisualTreeHelper.GetParent(line) as Panel)?.Children.Remove(line);
        well!.Margin = new Thickness(-Outward, upward ? Below - Above : Apart, -Outward, 0);
        nothing.Margin = upward ? new Thickness(4, 0, 4, 0) : new Thickness(4, Apart, 4, 8);
        head.Margin = new Thickness(0, upward ? Apart : 0, 0, 0);
        shelf.Margin = new Thickness(0, 0, 0, upward ? Above - Below : 0);
        Held = upward ? new StackPanel { Children = { well, nothing, head, shelf } } : new StackPanel { Children = { head, shelf, well, nothing } };
    }

    /// Made anew in another style, theme or size. The keyboard stays on what it was on.
    public void Restyle() => Kept(this, Build);

    /// What is on the taskbar or can be taken back is something else now.
    public void Follow()
    {
        head.Follow();
        shelf.Follow();
    }

    /// Shows these settings in place of the ones it had, or with none a line that says how to choose a part. `another`:
    /// they are another part's, from their first line. The keyboard stays on the line it was on.
    public void Fill(TaskbarEditRows? content, bool another) => Kept(scroll, () =>
    {
        head.Follow();
        rows?.CloseLists();
        rows = content;
        if (content is not null) content.Margin = new Thickness(Inset, 0, Inset, 0); // in what scrolls, which would cut the shadow of a tile at its side
        scroll.Content = content;
        if (another) scroll.ScrollToTop();
        Turn();
    });

    private void Turn()
    {
        well!.Visibility = rows is null ? Visibility.Collapsed : Visibility.Visible;
        nothing.Visibility = rows is null ? Visibility.Visible : Visibility.Collapsed;
        nothing.Text = edit.View == TaskbarView.Island
            ? Tr("아일랜드에서 원하는 부분을 누르면 여기에 설정이 나옵니다", "Press a part on the island to see its settings here")
            : Tr("작업표시줄에서 원하는 부분을 누르면 여기에 설정이 나옵니다", "Press a part on the taskbar to see its settings here");
    }

    /// Runs `change`, which makes what is in `place` anew, and puts the keyboard on what is called as what had it.
    private void Kept(DependencyObject place, Action change)
    {
        string? line = Keyboard.FocusedElement is FrameworkElement e && e != place && ((Visual)place).IsAncestorOf(e) ? AutomationProperties.GetName(e) : null;
        change();
        if (line is { Length: > 0 })
            Dispatcher.BeginInvoke(() =>
            {
                if (Find(place, line) is { } same) Keyboard.Focus(same);
            }, DispatcherPriority.Input);
    }

    /// The next PlaceBy puts it anew.
    public void Loosen() => by = null;

    /// Beside the taskbar, its middle on `part`'s (screen pixels).
    public void PlaceBy(TaskbarLayout now, Int32Rect part)
    {
        by = now;
        across = part;
        if (upward != (now.Edge == 2))
        {
            upward = !upward;
            Kept(this, Arrange);
        }
        Refit();
    }

    /// As large as what it shows now, where it is.
    public void Refit()
    {
        if (by is not { } l) return;
        var free = Free(l);
        double k = l.Scale * Theme.Scale;
        Across = Math.Min(Wide, Math.Floor(free.Width / k));
        shelf.Fit(Across - 2 * Side);
        scroll.MaxHeight = double.PositiveInfinity;
        var need = Need(l.Scale);
        if (need.Height > free.Height && rows is not null)
        {
            scroll.MaxHeight = Math.Max(Least, scroll.DesiredSize.Height - (need.Height - free.Height) / k);
            need = Need(l.Scale);
        }
        at = TaskbarEditPlace.Card(l.Edge, free, new Rect(across.X, across.Y, across.Width, across.Height), need);
        Lay(at, l.Scale);
    }

    /// The taskbar, now there, runs under it, or lies along its edge wholly past the card.
    public bool Astray(TaskbarLayout now)
    {
        if (!Placed) return false;
        var taskbar = new Rect(now.Bounds.X, now.Bounds.Y, now.Bounds.Width, now.Bounds.Height);
        return at.IntersectsWith(taskbar) || (now.Upright ? taskbar.Bottom < at.Top || taskbar.Top > at.Bottom : taskbar.Right < at.Left || taskbar.Left > at.Right);
    }

    /// The line with that name (AutomationProperties) that takes the keyboard.
    private static FrameworkElement? Find(DependencyObject under, string name)
    {
        var left = new Queue<DependencyObject>([under]);
        while (left.TryDequeue(out var d))
        {
            if (d is FrameworkElement { Focusable: true } e && AutomationProperties.GetName(e) == name) return e;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) left.Enqueue(VisualTreeHelper.GetChild(d, i));
        }
        return null;
    }

    /// QA: where it is (screen pixels, without its shadow's room), and every chip it has shown.
    internal Rect AtForQa => at;

    internal void ShowAllForQa() => shelf.ShowAllForQa();
}
