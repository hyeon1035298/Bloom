using System;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Bloom.Native;

namespace Bloom.Ui;

/// The press beside something light (a menu, a list, a picker, a card), which closes it. It is used up by that, its
/// release too: many of Bloom's parts act on the release alone, so what lies under it would answer, and the control
/// a list was opened from would open it again. Popups tell of theirs (LightPopup); a card inside a window is watched here
/// (Closes).
internal static class OutsidePress
{
    [ThreadStatic] private static object? closed;
    [ThreadStatic] private static Action? after;

    static OutsidePress()
    {
        EventManager.RegisterClassHandler(typeof(Window), UIElement.PreviewMouseDownEvent, new MouseButtonEventHandler((_, _) =>
        {
            closed = null;
            RunAfter(); // the click before ended where no window of Bloom's heard it
        }), true);
        EventManager.RegisterClassHandler(typeof(Window), UIElement.PreviewMouseUpEvent, new MouseButtonEventHandler((_, e) =>
        {
            // while something has the mouse the release is that one's (a popup under the one closed waits for it)
            if (closed is not null && e.ChangedButton == MouseButton.Left && Mouse.Captured is null) e.Handled = true;
        }), true);
        EventManager.RegisterClassHandler(typeof(Window), UIElement.MouseUpEvent, new MouseButtonEventHandler((_, _) => RunAfter()), true);
    }

    /// What the click being handled now closed and was used up by; null when it is an ordinary one.
    public static object? Closed => closed;

    /// The press being handled now closed `what`: nothing else gets it.
    public static void UseUp(object what) => closed = what;

    /// While `card` shows, a press in its window outside it and outside `own` (what opened it, what belongs with it) calls
    /// `close`, the window's caption and edges included. `click` says what else that press does.
    public static void Closes(FrameworkElement card, Action close, OutsideClick click, params FrameworkElement[] own)
    {
        UIElement? root = null;
        HwndSource? source = null;
        MouseButtonEventHandler pressed = (_, e) =>
        {
            var at = e.OriginalSource as DependencyObject;
            if (Within(at, card) || Array.Exists(own, part => Within(at, part))) return;
            if (click == OutsideClick.GoesFirst)
            {
                after = close;
                return;
            }
            if (click == OutsideClick.UsedUp)
            {
                UseUp(card);
                e.Handled = true;
            }
            close();
        };
        HwndSourceHook caption = (IntPtr _, int msg, IntPtr _, IntPtr _, ref bool _) =>
        {
            if (msg is Win32.WM_NCLBUTTONDOWN or Win32.WM_NCRBUTTONDOWN) close();
            return IntPtr.Zero;
        };
        void Watch()
        {
            root?.RemoveHandler(UIElement.PreviewMouseDownEvent, pressed);
            source?.RemoveHook(caption);
            (root, source) = (null, null);
            if (!card.IsVisible || PresentationSource.FromVisual(card) is not HwndSource shown) return;
            (root, source) = (shown.RootVisual as UIElement, shown);
            root?.AddHandler(UIElement.PreviewMouseDownEvent, pressed, true);
            source.AddHook(caption);
        }
        card.IsVisibleChanged += (_, _) => Watch();
        if (card.IsVisible) Watch();
    }

    private static void RunAfter()
    {
        var run = after;
        after = null;
        run?.Invoke();
    }

    /// Whether `at` is in `part`, or in a popup opened from it.
    internal static bool Within(DependencyObject? at, FrameworkElement part)
    {
        while (at is not null && !ReferenceEquals(at, part))
            at = at is Popup { PlacementTarget: { } anchor } ? anchor : (at is Visual or Visual3D ? VisualTreeHelper.GetParent(at) : null) ?? LogicalTreeHelper.GetParent(at);
        return at is not null;
    }
}
