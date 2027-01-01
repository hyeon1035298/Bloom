using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Bloom.Core;
using Bloom.App;
using System.Linq;

namespace Bloom.Ui;

/// A swipe scrolls. A finger kept down on a block takes it, or opens its menu if it does not move.
internal sealed partial class Launcher
{
    /// How long a finger stays on a block of the finished home until the edit begins, and on one of the edited home until it takes it.
    private const int StayMs = 500, TakeMs = 250;

    /// Moved less than this, in dip, a finger is still where it was put down.
    private const double FingerStill = 8;

    private sealed class Finger(TouchDevice device, string? key, Point start, double scroll, bool line)
    {
        public readonly TouchDevice Device = device;
        public readonly string? Key = key;
        public readonly Point Start = start;
        public readonly double Scroll = scroll;
        public readonly bool Line = line; // a line lies under it
        public bool Kept, Stayed, Moved; // it takes the block; it has stayed on it so long
    }

    private Finger? finger;
    private readonly DispatcherTimer fingerStays = new();

    private void ForgetFinger()
    {
        finger = null;
        fingerStays.Stop();
    }

    private void WireHomeTouch()
    {
        fingerStays.Tick += (_, _) =>
        {
            fingerStays.Stop();
            if (finger is not { Moved: false } f || !f.Device.IsActive || !IsVisible || Busy
                || Mode != Mode.Root || box.Text.Length != 0 || f.Key is null || homeGrid.Sheet?.Active[f.Key] is null) return;
            if (!f.Device.Capture(this)) return;
            f.Kept = f.Stayed = true;
            if (!HomeEditing) ToggleHomeEdit();
            ChooseBlock(f.Key);
        };
        PreviewTouchDown += (_, e) =>
        {
            LoseGone();
            if (Busy || Mode != Mode.Root || box.Text.Length != 0 || finger is not null
                || homeGrid.Sheet is not { } sheet || tried is not null) return;
            var p = e.GetTouchPoint(homeGrid).Position;
            var here = e.GetTouchPoint(scroll).Position;
            if (!new Rect(scroll.RenderSize).Contains(here)) return;
            bool line = false;
            if (HomeEditing)
            {
                if (editLayer is null || e.OriginalSource != editLayer) return;
                line = GripAt(e.GetTouchPoint(editLayer).Position, touch: true) is not null;
            }
            else if (e.OriginalSource is not DependencyObject origin || !homeGrid.IsAncestorOf(origin)) return;
            string? key = sheet.Shown.Places.FirstOrDefault(b => sheet.Box(b.Key).Contains(p)).Key;
            if (key is null && !line) return;
            finger = new Finger(e.TouchDevice, key, here, scroll.VerticalOffset, line);
            if (!line)
            {
                // The chosen block is taken at once. Pressed and let go it opens nothing.
                finger.Kept = HomeEditing && key is not null && ChosenKeys.Contains(key);
                fingerStays.Interval = TimeSpan.FromMilliseconds(HomeEditing ? TakeMs : StayMs);
                fingerStays.Start();
            }
            if (HomeEditing) e.Handled = e.TouchDevice.Capture(this);
        };
        PreviewTouchMove += (_, e) =>
        {
            if (finger is not { } f || e.TouchDevice != f.Device) return;
            var by = e.GetTouchPoint(scroll).Position - f.Start;
            e.Handled = HomeEditing;
            if (Busy || !f.Moved && by.Length < FingerStill) return;
            fingerStays.Stop();
            f.Moved = true;
            if (!HomeEditing)
            {
                ForgetFinger(); // let the scroll viewer pan
                return;
            }
            // The home may have changed since the finger came down: what lies there is looked up only now.
            var from = scroll.TranslatePoint(f.Start, homeGrid);
            Point Hand() => f.Device.GetTouchPoint(homeGrid).Position;
            if (f.Line && homeGrid.Sheet is { } sheet && GripAt(homeGrid.TranslatePoint(from, list), touch: true) is { } grip) Take(new LineHold(f.Device, Hand, from, sheet, grip));
            else if (!f.Kept) scroll.ScrollToVerticalOffset(f.Scroll - by.Y);
            else if (f.Key is not null && BlockOf(f.Key) is { } block && BoxOf(block) is { } at)
            {
                var held = new Hold(f.Device, Hand, from) { Key = f.Key, Keys = block.Keys, Block = at, Grab = scroll.TranslatePoint(f.Start, at) };
                if (Take(held)) Lift(held);
            }
        };
        PreviewTouchUp += (_, e) =>
        {
            if (finger is not { } f || e.TouchDevice != f.Device) return;
            ForgetFinger();
            if (!HomeEditing) return;
            e.Handled = true;
            e.TouchDevice.Capture(null);
            if (inHand?.By == f.Device) LetGo();
            else if (!f.Moved && f.Key is not null)
            {
                ChooseBlock(f.Key);
                if (f.Stayed) PickTouched(f.Key);
            }
        };
        // A finger can leave before the hold captures it. Its Up may then go to another window.
        TouchLeave += CancelContact;
        LostTouchCapture += CancelContact;
        void CancelContact(object? sender, TouchEventArgs e)
        {
            if (finger is not { } f || f.Device != e.TouchDevice || f.Device.Captured == this) return;
            if (inHand?.By == f.Device) EmptyHand();
            else ForgetFinger();
        }
        Unloaded += (_, _) => EmptyHand();
    }

    private void PickTouched(string key) => ShowBlockMenu(key, keyed: false);
}
