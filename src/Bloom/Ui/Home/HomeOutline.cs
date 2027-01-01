using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Media;

namespace Bloom.Ui;

/// Round the chosen block, with a handle inside each edge that can be pulled by itself. It takes no pointer: the layer it is on
/// knows what a press there means.
internal sealed class HomeOutline : FrameworkElement
{
    private const double Line = 1;

    /// The middle of a handle, inside the line.
    private const double Inside = 10.5;

    /// The accent in the line, softer than on what is pressed.
    private const byte LineAlpha = 158;

    private Rect box = Rect.Empty;
    private CornerRadius corners;
    private bool low, left, right, lit;

    public HomeOutline() => IsHitTestVisible = false;

    /// The line of what is pointed at or pulled.
    public static Pen LitLine => new(new SolidColorBrush(Theme.P.Accent.Color with { A = LineAlpha }), Line);

    /// Round `box` (Rect.Empty: nothing is chosen), with a handle at the edges that can move. `lit`: one of them is under the
    /// pointer or in the hand.
    public void Show(Rect box, CornerRadius corners, bool low, bool left, bool right, bool lit)
    {
        lit |= Theme.P.ContrastTheme;
        if ((this.box, this.corners, this.low, this.left, this.right, this.lit) == (box, corners, low, left, right, lit)) return;
        (this.box, this.corners, this.low, this.left, this.right, this.lit) = (box, corners, low, left, right, lit);
        InvalidateVisual();
    }

    /// QA and tests: what it lies round, which edges can be pulled and whether one is.
    public (Rect Box, bool Low, bool Left, bool Right, bool Lit) ShownForQa => (box, low, left, right, lit);

    protected override void OnRender(DrawingContext dc)
    {
        if (box.IsEmpty) return;
        dc.DrawGeometry(null, lit ? LitLine : new Pen(Theme.P.EdgeStrong, Line), SmoothBorder.Shape(box, corners));
        var ink = lit ? Theme.P.Accent : Theme.P.TextFaint;
        double x = box.Left + box.Width / 2, y = box.Top + box.Height / 2;
        if (low) HomeLineMarks.DrawHandle(dc, new Point(x, box.Bottom - Inside), false, ink);
        if (left) HomeLineMarks.DrawHandle(dc, new Point(box.Left + Inside, y), true, ink);
        if (right) HomeLineMarks.DrawHandle(dc, new Point(box.Right - Inside, y), true, ink);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    /// What is chosen, by its name (AutomationProperties.Name), told when it changes: the keyboard stays in the search line.
    public void Say(string name)
    {
        if (UIElementAutomationPeer.CreatePeerForElement(this) is Peer peer)
            peer.RaiseNotificationEvent(AutomationNotificationKind.Other, AutomationNotificationProcessing.MostRecent, name, "home-block");
    }

    private sealed class Peer(HomeOutline owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

        protected override string GetClassNameCore() => nameof(HomeOutline);
    }
}
