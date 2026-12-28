using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.App;

namespace Bloom.Ui;

/// The inside of the system window: the head of the page, the page, which scrolls where the screen is too low for it, and
/// its foot. It draws itself anew at each change (SystemPages.Changed) and puts the keyboard where that says.
internal sealed class SystemView : Grid
{
    private readonly SystemContext context;
    private readonly SystemMenus menus;
    private readonly PageTurn turn = new();
    private readonly StackPanel inside = new();
    private readonly ScrollViewer scroll;
    private readonly ToastCard toast = new() { Padding = new Thickness(14, 7, 14, 8), Margin = new Thickness(SystemLines.Edge, 0, SystemLines.Edge, SystemLines.Gap) };

    private SystemPage? shown;
    private SystemHead? head;
    private SystemPageView page = null!;
    private SystemFoot foot = null!;
    private UIElement? held; // what had the keyboard last
    private bool placing;

    public SystemView(SystemContext context)
    {
        (this.context, menus) = (context, new SystemMenus(context));
        Width = SystemLines.Width;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        scroll = ToolUi.Scroll(inside);
        SetRow(scroll, 1);
        SetRow(toast, 1);
        SetZIndex(toast, 1);
        Children.Add(scroll);
        Children.Add(toast);
        GotKeyboardFocus += (_, e) => held = e.NewFocus as UIElement;
        PreviewMouseDown += (_, _) =>
        {
            if (held is { IsMouseOver: false }) held = null; // it is left, not lost
        };
        context.Pages.Changed += Read;
        context.Pages.Says += toast.Say;
        Read();
    }

    internal SystemMenus Menus => menus;

    private void Read()
    {
        if (context.Pages.Page == shown)
        {
            head?.Read();
            page.Read();
            foot.Read();
        }
        else Turn();
        if (placing) return;
        placing = true;
        Dispatcher.BeginInvoke(PlaceKeyboard, DispatcherPriority.Loaded); // once it is laid out
    }

    /// Makes the page that was gone to.
    private void Turn()
    {
        long began = turn.Begin(this, shown is not null);
        int side = context.Pages.Page == SystemPage.Parts ? -1 : 1;
        shown = context.Pages.Page;
        if (head is not null) Children.Remove(head);
        if (foot is not null) Children.Remove(foot);
        head = shown == SystemPage.Parts ? null : new SystemHead(context.Pages);
        page = SystemPageView.Of(context, menus);
        page.Margin = new Thickness(SystemLines.Edge, head is null ? SystemLines.Edge : 0, SystemLines.Edge, 0);
        foot = new SystemFoot(context, menus);
        SetRow(foot, 2);
        if (head is not null) Children.Add(head);
        Children.Add(foot);
        inside.Children.Clear();
        inside.Children.Add(page);
        scroll.ScrollToTop();
        turn.Show(page, began, side, vertical: true);
    }

    // ── the keyboard ────────────────────────────────────────────────────────────────────────────
    private void PlaceKeyboard()
    {
        placing = false;
        // while something is under way what was pressed for it is off for a moment, and has the keyboard again after it
        bool waits = context.Pc.Joining is { Step: PcJoinStep.Connecting } || context.Pc.Pairing is { Step: PcPairStep.Working };
        bool lost = !waits && held is { } was && !(was.IsVisible && was.IsEnabled && IsAncestorOf(was));
        if (context.Pages.TakeFocus(place => At(this, place) is not null, lost) is { } to) At(this, to)?.Focus();
    }

    /// The piece at a place (SystemPages) that can take the keyboard now.
    private static UIElement? At(DependencyObject under, string place)
    {
        if (under is UIElement { IsVisible: true, IsEnabled: true, Focusable: true } piece && AutomationProperties.GetAutomationId(piece) == place) return piece;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(under); i++)
            if (At(VisualTreeHelper.GetChild(under, i), place) is { } inside) return inside;
        return null;
    }

    /// A key that nothing in it has taken while nothing in it has the keyboard; false: it is not for this.
    public bool Take(Key key)
    {
        if (IsKeyboardFocusWithin) return false;
        switch (key)
        {
            case Key.Down or Key.Right:
                return MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
            case Key.Up or Key.Left:
                return MoveFocus(new TraversalRequest(FocusNavigationDirection.Last));
            case Key.PageDown:
                scroll.PageDown();
                return true;
            case Key.PageUp:
                scroll.PageUp();
                return true;
            case Key.End:
                scroll.ScrollToEnd();
                return true;
            case Key.Home:
                scroll.ScrollToHome();
                return true;
            default:
                return false;
        }
    }
}
