using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Bloom.Ui;

/// The popup of everything light: a menu, a list, a picker. A press outside it closes it and does nothing else
/// (OutsidePress), and so does Esc. WPF closes such a popup only while the popup has the mouse and hears the press, so this
/// one takes the mouse from whatever held it as it opened, and looks itself for presses on other programs' windows
/// (PressElsewhere).
internal sealed class LightPopup : Popup
{
    [ThreadStatic] private static List<LightPopup>? shown;

    private readonly PressElsewhere elsewhere;
    private readonly MenuOpening opening = new();

    static LightPopup() => EventManager.RegisterClassHandler(typeof(Window), PreviewKeyDownEvent, new KeyEventHandler(OnKey));

    public LightPopup()
    {
        AllowsTransparency = true;
        StaysOpen = false;
        PopupAnimation = PopupAnimation.None;
        elsewhere = new(() => IsOpen = false, () =>
        {
            if (IsOpen && Mouse.Captured is null) TakeMouse(); // what had it in the popup left the popup with it
        });
    }

    /// Its card does more on Esc than close, and takes the key itself.
    public bool OwnEsc { get; init; }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        shown ??= [];
        shown.Remove(this);
        shown.Add(this);
        if (Mouse.Captured is { } holder && !ReferenceEquals(holder, PresentationSource.FromVisual(Child)?.RootVisual)) Mouse.Capture(null);
        if (Mouse.Captured is null) TakeMouse();
        elsewhere.Start();
        if (Child is FrameworkElement card && Motion.ByPointer && Motion.Moves)
        {
            if (card.IsVisible) OpenCard(card);
            else card.Loaded += Ready;
        }
    }

    private void Ready(object sender, RoutedEventArgs e)
    {
        var card = (FrameworkElement)sender;
        card.Loaded -= Ready;
        if (IsOpen && card == Child) OpenCard(card);
    }

    private void OpenCard(FrameworkElement card)
    {
        if (PresentationSource.FromVisual(card) is null || !card.RenderTransform.Value.IsIdentity) return;
        var anchor = Placement is PlacementMode.Mouse or PlacementMode.MousePoint ? null : PlacementTarget;
        opening.Open(card, MenuOpening.Corner(card, anchor));
    }

    protected override void OnClosed(EventArgs e)
    {
        if (!IsOpen) // told of later than it closes: it may be open again
        {
            opening.Finish();
            if (Child is FrameworkElement card) card.Loaded -= Ready;
            elsewhere.Stop();
            shown?.Remove(this);
        }
        base.OnClosed(e);
    }

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        bool was = IsOpen;
        base.OnPreviewMouseLeftButtonDown(e);
        if (was && !IsOpen) OutsidePress.UseUp(this);
    }

    /// Esc closes the one opened last, before the window or the page under it takes the key.
    private static void OnKey(object sender, KeyEventArgs e)
    {
        if (shown?.FindLast(p => p.IsOpen) is not { } top) return;
        top.opening.Finish();
        if (e.Key != Key.Escape || top.OwnEsc) return;
        top.IsOpen = false;
        e.Handled = true;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        opening.Finish();
        base.OnPreviewKeyDown(e);
    }

    /// Has WPF give the popup the mouse, which it does as StaysOpen goes off.
    private void TakeMouse()
    {
        StaysOpen = true;
        StaysOpen = false;
    }
}
