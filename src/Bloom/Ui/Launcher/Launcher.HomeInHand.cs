using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace Bloom.Ui;

/// What is in the hand while the home is edited: a block, a part of one or a tile (Launcher.HomeDrag.cs), or a line of the home
/// (Launcher.HomeEditSize.cs), and never more than one of them. It is taken here, follows the pointer by one frame clock, and is
/// let go, given up or lost here, by the mouse and by a finger alike. Until it is out of the hand nothing else changes the home:
/// what letting go does was worked out from the home it was taken in.
internal sealed partial class Launcher
{
    /// `By`: the element that has the mouse for it, or the finger. `Hand`: where that is now, in the columns' coordinates, and `From`:
    /// where it took it.
    private abstract class InHand(object by, Func<Point> hand, Point from)
    {
        public readonly object By = by;
        public readonly Func<Point> Hand = hand;
        public readonly Point From = from;
        public bool Moved; // it goes with the hand
        public bool GivenUp; // it is back where it was, and the rest of the press does nothing
    }

    private InHand? inHand;
    private bool refreshAfterHold; // data changed while the mouse was down on the home (Held): the list follows after it
    private UsageHand? accounts;
    private bool swallowUp; // what a button held is gone with that still down, or its press closed a menu: its release clicks nothing

    private Hold? HeldBlock => inHand is Hold { GivenUp: false } block ? block : null;
    private LineHold? HeldLine => inHand is LineHold { GivenUp: false } line ? line : null;

    private bool Busy => inHand is not null;

    /// The mouse button is down on what a new drawing would take from under it (Busy, an icon or an account), or an account's name
    /// is being typed: the drawing waits until that is over (CatchUp).
    private bool Held => Busy || strips.Exists(s => s.Icons.Pressed) || accounts is { Busy: true };

    /// What the AI accounts on the home are taken hold of with. The press that ends a name may have put the launcher away:
    /// opened again it is drawn anew by itself.
    internal UsageHand Accounts => accounts ??= new UsageHand(() =>
    {
        if (IsShowing) Refresh(true);
    }, CatchUp, () =>
    {
        if (IsActive) FocusBox();
    });

    private Point OfMouse() => Mouse.GetPosition(homeGrid);

    /// Whether the hand has gone so far from the press that it is no click any more.
    private static bool Drags(Vector by) =>
        Math.Abs(by.X) >= SystemParameters.MinimumHorizontalDragDistance || Math.Abs(by.Y) >= SystemParameters.MinimumVerticalDragDistance;

    private bool Take(InHand what)
    {
        if (Busy) return false;
        ScrollGlide.End(scroll);
        inHand = what;
        Motion.Start(OnHandFrame);
        if (what is LineHold) ShowTaken();
        return true;
    }

    /// The same by the mouse, which the element pressed has until the button comes up.
    private void Press(InHand what)
    {
        if (!Busy && homeGrid.Sheet is not null && what.By is UIElement source && source.CaptureMouse()) Take(what);
    }

    /// The mouse on what was pressed: past the system's drag distance the press is a drag, and else a click where it is let go.
    private void WireHold(FrameworkElement source)
    {
        source.MouseMove += (_, e) =>
        {
            if (HeldBlock is { Moved: false } h && h.By == source && Drags(e.GetPosition(homeGrid) - h.From)) Lift(h);
        };
        source.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (inHand?.By != source) return;
            e.Handled = true;
            LetGo();
        };
        source.LostMouseCapture += (_, _) =>
        {
            if (inHand?.By == source) EmptyHand();
        };
    }

    private void OnHandFrame(double now)
    {
        if (HeldBlock is { Moved: true } h)
        {
            Carry(h);
            if (MakeNext(h.At)) FindPart(h);
        }
        PullLine();
        if (HeldLine is { Moved: true, Last: { } at } line) MakeNext(at, pulls: Motion.Time - line.Since < RestsAfter);
    }

    /// The button or the finger comes up. What that does is worked out where the hand is now, and done once nothing is in it.
    private void LetGo()
    {
        if (inHand is not { } what) return;
        var does = what.GivenUp ? null : what is LineHold line ? PutLine(line) : Put((Hold)what);
        TakeOut(what);
        does?.Invoke();
        MakeRest();
    }

    /// Esc: it goes back at once, and what has it lets go of nothing.
    private bool GiveUp()
    {
        if (inHand is not { GivenUp: false } what) return false;
        what.GivenUp = true;
        SetDown(what);
        MakeRest();
        return true;
    }

    /// What is in the hand goes back and is out of it with the button or the finger still down: the mouse was lost, or the edited home
    /// is no longer there to let go over.
    private void EmptyHand()
    {
        ForgetFinger();
        if (inHand is not { } what) return;
        GiveUp();
        swallowUp = what.By is UIElement;
        TakeOut(what);
    }

    private void TakeOut(InHand what)
    {
        inHand = null;
        if (!what.GivenUp) SetDown(what);
        if (what.By is UIElement { IsMouseCaptured: true } source) source.ReleaseMouseCapture();
        else if (what.By is TouchDevice { Captured: not null } device) device.Capture(null);
        CatchUp();
    }

    /// It is with the hand no more, and what was hidden for it is there again.
    private void SetDown(InHand what)
    {
        Motion.Stop(OnHandFrame);
        edgeScroll.Stop();
        if (what is LineHold line) Unpull(line);
        else Unlift((Hold)what);
    }

    /// Something is pressed anew: a button or a finger that came up where it was not told of has nothing any more.
    private void LoseGone()
    {
        if (finger is { Device.IsActive: false }) ForgetFinger();
        if (inHand?.By is TouchDevice { IsActive: false } or UIElement { IsMouseCaptured: false }) EmptyHand();
    }

    /// A refresh put off while something was held or dragged comes now.
    private void CatchUp()
    {
        if (!refreshAfterHold) return;
        refreshAfterHold = false;
        Dispatcher.BeginInvoke(() => DataChanged(), DispatcherPriority.Background);
    }
}
