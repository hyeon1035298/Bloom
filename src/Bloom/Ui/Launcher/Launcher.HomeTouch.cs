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
    private sealed class Finger(TouchDevice device, string key, Point start, double scroll, HomeEdge edge)
    {
        public readonly TouchDevice Device = device;
        public readonly string Key = key;
        public readonly Point Start = start;
        public readonly double Scroll = scroll;
        public readonly HomeEdge Edge = edge;
        public bool Kept, Moved;
    }

    private Finger? finger;

    private void WireHomeTouch()
    {
        var wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        wait.Tick += (_, _) =>
        {
            wait.Stop();
            if (finger is not { Moved: false } f || !f.Device.IsActive || !IsVisible || Busy
                || Mode != Mode.Root || box.Text.Length != 0 || homeGrid.Sheet?.Active[f.Key] is null) return;
            if (!f.Device.Capture(this)) return;
            f.Kept = true;
            if (!HomeEditing) ToggleHomeEdit();
            ChooseBlock(f.Key);
        };
        PreviewTouchDown += (_, e) =>
        {
            if (Busy || Mode != Mode.Root || box.Text.Length != 0 || finger is not null
                || homeGrid.Sheet is not { } sheet || tried is not null) return;
            var p = e.GetTouchPoint(homeGrid).Position;
            var here = e.GetTouchPoint(scroll).Position;
            if (!new Rect(scroll.RenderSize).Contains(here)) return;
            HomeEdge edge = HomeEdge.None;
            if (HomeEditing)
            {
                if (editLayer is null || e.OriginalSource != editLayer && e.OriginalSource != editLayer.Outline) return;
                edge = editLayer.Outline.EdgeAt(e.GetTouchPoint(editLayer.Outline).Position, touch: true);
            }
            else if (e.OriginalSource is not DependencyObject origin || !homeGrid.IsAncestorOf(origin)) return;
            string? key = edge == HomeEdge.None ? sheet.Shown.Places.FirstOrDefault(b => sheet.Box(b.Key).Contains(p)).Key : ChosenBlock?.Key;
            if (key is null or HomeSizing.Free) return;
            finger = new Finger(e.TouchDevice, key, here, scroll.VerticalOffset, edge);
            if (edge == HomeEdge.None) wait.Start();
            if (HomeEditing) e.Handled = e.TouchDevice.Capture(this);
        };
        PreviewTouchMove += (_, e) =>
        {
            if (finger is not { } f || e.TouchDevice != f.Device) return;
            var by = e.GetTouchPoint(scroll).Position - f.Start;
            e.Handled = HomeEditing;
            if (!f.Moved && by.Length < ChangeAim) return;
            wait.Stop();
            f.Moved = true;
            if (!HomeEditing)
            {
                finger = null; // let the scroll viewer pan
                return;
            }
            if (f.Edge != HomeEdge.None)
            {
                StretchBy(f.Edge, by);
                return;
            }
            if (!f.Kept)
            {
                scroll.ScrollToVerticalOffset(f.Scroll - by.Y);
                return;
            }
            if (hold is null && BlockOf(f.Key) is { } block && BoxOf(block) is { } at)
            {
                hold = new Hold
                {
                    Source = at,
                    Key = f.Key,
                    Block = at,
                    Keys = block.Keys,
                    From = scroll.TranslatePoint(f.Start, homeGrid),
                    Grab = scroll.TranslatePoint(f.Start, at),
                };
                Lift(hold);
            }
            if (hold is { Cancelled: false } h) HoldOver(h, e.GetTouchPoint(homeGrid).Position);
        };
        PreviewTouchUp += (_, e) =>
        {
            if (finger is not { } f || e.TouchDevice != f.Device) return;
            finger = null;
            wait.Stop();
            if (!HomeEditing) return;
            e.Handled = true;
            e.TouchDevice.Capture(null);
            if (f.Edge != HomeEdge.None) StretchDone(f.Edge, true);
            else if (f.Kept && hold is not null) DropHeld();
            else if (!f.Moved)
            {
                ChooseBlock(f.Key);
                if (f.Kept) PickTouched(f.Key);
            }
        };
        // A finger can leave before the hold captures it. Its Up may then go to another window.
        TouchLeave += CancelContact;
        LostTouchCapture += CancelContact;
        void CancelContact(object? sender, TouchEventArgs e)
        {
            if (finger is not { } f || f.Device != e.TouchDevice || f.Device.Captured == this) return;
            finger = null;
            wait.Stop();
            if (f.Edge != HomeEdge.None) CancelStretch();
            if (f.Kept && CancelHold()) EndHold();
        }
        Unloaded += (_, _) =>
        {
            wait.Stop();
            finger = null;
        };
    }

    private void PickTouched(string key) => ShowBlockMenu(key, keyed: false);
}
