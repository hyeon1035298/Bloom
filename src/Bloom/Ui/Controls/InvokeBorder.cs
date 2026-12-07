using System;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;

namespace Bloom.Ui;

/// A SmoothBorder that works as a button for screen readers and UI automation too: a Button named by its tooltip
/// (unless AutomationProperties.Name says otherwise) whose Invoke does what a click does. The window buttons the glass
/// windows draw themselves (GlassFrame.HeadButton), as Windows' own caption buttons and 이슬's lights are buttons.
internal sealed class InvokeBorder(Action invoke) : SmoothBorder
{
    private readonly Action click = invoke;

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(InvokeBorder owner) : FrameworkElementAutomationPeer(owner), IInvokeProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;

        protected override string GetClassNameCore() => "Button";

        protected override string GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : owner.ToolTip as string ?? "";

        public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.Invoke ? this : base.GetPattern(pattern);

        public void Invoke()
        {
            if (!owner.IsEnabled) throw new ElementNotEnabledException();
            owner.Dispatcher.BeginInvoke(owner.click); // after UI Automation's call returns, as a click's work runs
        }
    }
}
