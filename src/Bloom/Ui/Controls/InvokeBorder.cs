using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// A SmoothBorder that works as a button for screen readers and UI automation too: a Button named by its tooltip
/// (unless AutomationProperties.Name says otherwise) whose Invoke does what a click does. The window buttons the glass
/// windows draw themselves (GlassFrame.HeadButton), as Windows' own caption buttons are buttons.
internal class InvokeBorder(Action invoke) : SmoothBorder
{
    private readonly Action click = invoke;

    /// A click presses it: the button goes down on it and comes up on it. What it lies on hears neither, and the keyboard
    /// stays where it is. `plane`: it has no ground of its own, and one shows under the pointer.
    public void TakePointer(bool plane = false, FrameworkElement? tileIcon = null)
    {
        Cursor = Cursors.Hand;
        if (plane) Background = Brushes.Transparent;
        ButtonPress.On(this, plane ? over => Background = over ? Theme.P.Hover : Brushes.Transparent : null, tileIcon).Click = click;
    }

    /// Tab stops at it with the focus ring, and Enter and Space press it. After its corner is set, which the ring follows.
    /// `inside`: how much further it takes a press than what is seen of it, which is what the ring goes round.
    public void TakeKeyboard(double inside = 0)
    {
        TutorialParts.TabStop(this, Radii.Grown(CornerRadius, 2), new Thickness(-inside));
        TutorialParts.Keys(this, click, enter: true);
    }

    /// A button whose action turns something on or off also exposes its actual state, not just the action's name.
    public Func<bool>? IsOn { get; set; }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this, click, IsOn);

    internal static void Toggled(UIElement element, bool on)
    {
        if (UIElementAutomationPeer.FromElement(element) is Peer peer && AutomationPeer.ListenerExists(AutomationEvents.PropertyChanged))
            peer.RaisePropertyChangedEvent(TogglePatternIdentifiers.ToggleStateProperty, on ? ToggleState.Off : ToggleState.On, on ? ToggleState.On : ToggleState.Off);
    }

    /// The button a screen reader finds in `owner`, for a control that is a shape of its own too (Dropdown).
    internal class Peer(FrameworkElement owner, Action click, Func<bool>? isOn = null) : FrameworkElementAutomationPeer(owner), IInvokeProvider, IToggleProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;

        protected override string GetClassNameCore() => "Button";

        protected override string GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : ((FrameworkElement)Owner).ToolTip as string ?? "";

        public override object? GetPattern(PatternInterface pattern) =>
            pattern == PatternInterface.Invoke || (pattern == PatternInterface.Toggle && isOn is not null) ? this : base.GetPattern(pattern);

        public ToggleState ToggleState => isOn?.Invoke() == true ? ToggleState.On : ToggleState.Off;

        public void Toggle() => Invoke();

        public void Invoke()
        {
            if (!Owner.IsEnabled) throw new ElementNotEnabledException();
            Owner.Dispatcher.BeginInvoke(() =>
            {
                if (Owner.IsEnabled) click();
            });
        }
    }
}
