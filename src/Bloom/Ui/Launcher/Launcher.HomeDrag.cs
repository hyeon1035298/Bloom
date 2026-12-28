using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Bloom.App;
using Bloom.Core;

namespace Bloom.Ui;

/// A press lifts the picture of a block. The pointer moves it directly; after a short stay a new place
/// opens for the block on the grid. Nothing goes into the settings until the button comes up.
/// Data that changes meanwhile refreshes the list once the drag is over. Drawn anew under the mouse, the held block lost
/// the mouse, the drag ended, and the button let go then ran the row under it (seen with real input:
/// App\Qa\Captures.HomeInput.cs); a hold that loses the mouse anyway (홈 편집 ends) leaves that release to nothing.
internal sealed partial class Launcher
{
    private HomeColumns homeGrid = new() { Background = Brushes.Transparent }; // the wheel turns between the blocks too

    /// What a press on a block, a part of one or a tile holds. `Source` has the mouse; `Block`: the block's box
    /// (null: a tile, its block still off, or a part).
    private sealed class Hold
    {
        public required FrameworkElement Source;
        public required string Key;
        public FrameworkElement? Block;

        /// The blocks that go together, in their order: more than one for those drawn as one.
        public IReadOnlyList<string> Keys { get => field ?? [Key]; set; }

        public FrameworkElement? Part; // the one of those drawn as one that is held alone
        public Point From, At; // pressed here, last held over (the columns' coordinates)
        public Point Grab; // … this far into what it lifts
        public Action? Click; // let go where it was pressed
        public bool Moved, Lifted, Cancelled;
        public UIElement? Plate, Raised;
        public readonly TranslateTransform Move = new();
        public HomeSheet Sheet = null!;
        public HomePage Start = null!, Now = null!;
        public HomeFrame? AimFrame;
        public HomeFit Window = null!;
        public double Scroll;
        public Point? Aimed;
        public bool Swap;
        public string? Above, Layer;
        public HomePage? LayerAt;
        public UIElement? LayerWord;
        public string? Remaining;
        public IReadOnlyList<string>? Group;
        public Vector GroupOffset;
        public bool OverHome; // … over the home, where its block would land
        public BitmapSource? Look; // its picture as it stood, `LookSize` large (Launcher.HomeThrow.cs)
        public Size LookSize;
        public Rect Seen = Rect.Empty; // where it was seen as it was let go of, in the columns (Launcher.HomeSettle.cs)
        public HomeThrow? Thrown; // … under the mouse out of the launcher: let go now, it leaves the home

        public bool Tile => Block is null && Part is null;
    }

    private readonly EdgeScroll edgeScroll = new();
    private readonly DispatcherTimer hover = new() { Interval = TimeSpan.FromMilliseconds(90) };
    private const double ChangeAim = 8;

    private Hold? hold;
    private bool refreshAfterHold; // data changed while the mouse was down on the home (Held): the list follows after it
    private bool swallowUp; // a hold lost the mouse with the button down, or its press closed a menu: that button's release clicks nothing

    /// A lost mouse capture can leave a release over an unrelated row. Ignore it until the next press.
    private void WireHomeGrid()
    {
        WireHomeTouch();
        WirePages();
        overLayer.Tick += (_, _) => MarkLayer();
        hover.Tick += (_, _) =>
        {
            hover.Stop();
            if (hold is { Lifted: true } h) Aim(h);
        };
        PreviewMouseLeftButtonDown += (_, _) => swallowUp = false;
        PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (!swallowUp) return;
            swallowUp = false;
            e.Handled = true;
        };
    }

    /// A block is held, or an edge of the chosen one dragged.
    private bool Busy => hold is not null || stretch is not null;

    /// The mouse button is down on what a new drawing would take from under it (Busy, or an icon): the drawing waits
    /// until it is let go (CatchUp).
    private bool Held => Busy || strips.Exists(s => s.Icons.Pressed);

    /// A hidden block's tile in the drawer: pressed and moved, its picture is held over the home; let go where it was,
    /// `click` adds its block.
    private void WireCard(FrameworkElement card, string key, Action click)
    {
        card.PreviewMouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true; // the search line keeps the focus
            Press(card, key, null, e, click);
        };
        WireHold(card);
    }

    private void Press(FrameworkElement source, string key, FrameworkElement? block, MouseButtonEventArgs e, Action? click)
    {
        if (homeGrid.Sheet is null || !source.CaptureMouse()) return;
        ScrollGlide.End(scroll);
        var from = e.GetPosition(homeGrid);
        hold = new Hold { Source = source, Key = key, Block = block, From = from, At = from, Grab = e.GetPosition(block ?? source), Click = click };
    }

    /// The mouse on what was pressed (it has the mouse till let go): past the system's drag distance the press is a
    /// drag; let go, a drag puts it down (Put), a press is a click.
    private void WireHold(FrameworkElement source)
    {
        source.MouseMove += (_, e) =>
        {
            if (hold is not { Cancelled: false } h || h.Source != source) return;
            var p = e.GetPosition(homeGrid);
            if (!h.Moved)
            {
                if (Math.Abs(p.X - h.From.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(p.Y - h.From.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                Lift(h);
            }
            HoldOver(h, p);
        };
        source.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (hold is not { } h || h.Source != source) return;
            // where it is let go, against the columns as they are now (they may have come or gone since the last move)
            if (h.Lifted && !h.Cancelled && h.Thrown is null) Aim(h);
            if (!h.Cancelled) h.Thrown?.Away();
            EndHold(); // before the mouse goes: let go, it is not lost
            source.ReleaseMouseCapture();
            if (h.Moved || h.Cancelled) e.Handled = true; // a drag, or one Esc took back, is no click
            if (h.Cancelled) return;
            if (h.Moved) Put(h);
            else if (h.Click is { } click)
            {
                e.Handled = true;
                click();
            }
        };
        // lost with the button still down (홈 편집 ended under it): its release, when it comes, clicks nothing, not the
        // row it lands on
        source.LostMouseCapture += (_, _) =>
        {
            if (hold is not { } h || h.Source != source) return;
            swallowUp = true;
            h.Cancelled = true;
            EndHold();
        };
    }

    /// The press became a drag: what it holds lifts (a block out of its column onto a raised plate, a tile's picture out of
    /// the drawer) and the gap it opens is as tall as it is.
    private void Lift(Hold h)
    {
        h.Moved = h.Lifted = true;
        h.Sheet = homeGrid.Sheet!;
        h.Scroll = scroll.VerticalOffset;
        h.Start = h.Sheet.Active;
        h.Window = h.Sheet.Fit;
        if (h.Block is not null && h.Part is null && ChosenPlate is { } members && members.Contains(h.Key)) h.Group = members;
        if (h.Part is not null && BlockOf(h.Key) is { } group && group.Key == h.Key)
        {
            h.Remaining = group.Keys[1];
            h.Start = h.Start with { Places = [.. h.Start.Places.Select(p => p.Key == h.Key ? p with { Key = h.Remaining } : p)] };
        }
        if (h.Tile || h.Part is not null) h.Window = FitForNew(h.Sheet, h.Key);
        h.Now = h.Start;
        h.AimFrame = h.Sheet.Frame;
        ShowTools(false);
        if (h.Tile)
        {
            homeGrid.Preview(h.Start, h.Key);
            LiftTile(h);
            return;
        }
        PictureHeld(h);
        FoldDrawer(true);
        LiftPicture(h);
        homeGrid.Preview(h.Start, h.Key, h.Remaining, h.Group);
    }

    private static SmoothBorder Plate(Thickness margin)
    {
        var plate = new SmoothBorder { Background = Theme.P.Lifted, BorderBrush = Theme.P.PopupLine, BorderThickness = new Thickness(1), CornerRadius = Radii.Card, Margin = margin, IsHitTestVisible = false };
        plate.Lift(22, 5, 0.35);
        return plate;
    }

    /// What is held over `p` (the columns' coordinates): the gap where it would land, it under the mouse where it was
    /// taken; near the list's top or bottom edge the list scrolls on.
    private void HoldOver(Hold h, Point p)
    {
        h.At = p;
        if (h.Tile ? !TileOverHome(h, p) : ThrownAt(h, p))
        {
            LeaveLayer(h);
            hover.Stop();
            edgeScroll.Stop();
            return;
        }
        if (!h.Tile)
        {
            var at = homeGrid.TranslatePoint(p, list);
            (h.Move.X, h.Move.Y) = (at.X - h.Grab.X, at.Y - h.Grab.Y);
        }
        double y = homeGrid.TranslatePoint(p, scroll).Y;
        edgeScroll.Follow(scroll, EdgeScroll.Depth(y, scroll.ViewportHeight), () =>
        {
            if (h.Lifted) HoldOver(h, finger?.Device.GetTouchPoint(homeGrid).Position ?? Mouse.GetPosition(homeGrid));
        });
        if (hover.IsEnabled || h.Aimed is { } last && (p - last).Length < ChangeAim
            && h.Swap == Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return;
        hover.Start();
    }

    /// At the old place the home comes back exactly as it was, including all the breadths
    /// other blocks had to give up on the way there.
    private void Aim(Hold h)
    {
        if (h.Tile && !h.OverHome || h.Thrown is not null || h.Cancelled) return;
        var p = h.At;
        bool swap = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        bool back = h.Block is not null && (h.Group?.Any(k => h.Sheet.Box(k).Contains(p)) ?? h.Sheet.Box(h.Key).Contains(p));
        if (!back && h.Swap == swap && h.Aimed is { } last && (p - last).Length < ChangeAim) return;
        if (h.Above is not null && (back || swap || Under(h) != h.Above)) LeaveLayer(h);
        h.Aimed = p;
        h.Swap = swap;
        if (!back && !swap && h.Above is null) WaitForLayer(h);
        if (h.Above is not null) return;
        var next = back ? h.Start
            : h.Group is { Count: > 1 } many ? HomeCarry.To(h.Start, h.Now, many, p - h.Sheet.Origin, h.Window)
            : HomePlaces.Drop(h.Start, h.Now, h.Key, p - h.Sheet.Origin, h.Window, swap);
        if (next is null || next.Same(h.Now)) return;
        h.Now = next;
        homeGrid.Preview(next, h.Key, h.Remaining, h.Group);
        h.AimFrame = homeGrid.PreviewFrame;
        if (!h.Sheet.Folded) return;
        var slot = homeGrid.PreviewBox(h.Key);
        if (slot.IsEmpty) return;
        double top = homeGrid.TranslatePoint(slot.TopLeft, scroll).Y;
        double bottom = top + Math.Min(slot.Height, scroll.ViewportHeight);
        double by = top < 0 ? top : Math.Max(0, bottom - scroll.ViewportHeight);
        if (by != 0) ScrollGlide.By(scroll, by, Motion.Place);
    }

    private void Put(Hold h)
    {
        if (h.Thrown is not null)
        {
            TakeOff(h.Group is { Count: > 1 } group ? [.. group.SelectMany(KeysOf)] : h.Keys);
            return;
        }
        if (h.Layer is { } layer)
        {
            StackOn(h.Sheet, h.Key, layer, h.LayerAt);
            return;
        }
        if (h.Now.Same(h.Start)) return;
        if (h.Tile)
        {
            if (h.OverHome) AddBlock(h.Sheet, h.Key, h.Now);
            return;
        }
        if (!h.Seen.IsEmpty && h.Group is null) homeGrid.ComeFrom(h.Key, h.Seen);
        if (h.Part is null) ChangePage(h.Sheet, h.Key, h.Now);
        else
        {
            HomeHistory.Step(h.Key, () => h.Sheet.Keep(h.Now, separate: h.Key));
            chosen = (h.Key, false);
            Refresh(true);
        }
        if (h.Group is not { Count: > 1 }) Settle(h.Key);
        BringFromUnder();
    }

    private void Unlift(Hold h)
    {
        if (!h.Lifted) return;
        h.Lifted = false;
        overLayer.Stop();
        if (h.LayerWord is not null) editLayer?.Held.Children.Remove(h.LayerWord);
        hover.Stop();
        edgeScroll.Stop();
        h.Thrown?.Leave();
        ShowTools(true);
        h.Seen = SeenHeld(h);
        homeGrid.Preview(null);
        if (h.Cancelled)
        {
            ScrollGlide.End(scroll);
            scroll.ScrollToVerticalOffset(h.Scroll);
        }
        if (h.Tile) DropTile(h);
        else
        {
            FoldDrawer(false);
            if (h.Part is not null) h.Part.Opacity = 1;
            editLayer?.Held.Children.Clear();
            if (h.Group is { Count: > 1 } members && !h.Seen.IsEmpty)
            {
                var by = h.Seen.Location - h.Sheet.Box(h.Key).Location;
                foreach (string key in members) homeGrid.ComeFrom(key, Rect.Offset(h.Sheet.Box(key), by));
            }
            else if (h.Block is not null && !h.Seen.IsEmpty) homeGrid.ComeFrom(h.Key, h.Seen);
        }
    }

    private void EndHold()
    {
        if (hold is not { } h) return;
        hold = null;
        Unlift(h);
        CatchUp();
    }

    /// A refresh put off while something was held or dragged comes now.
    private void CatchUp()
    {
        if (!refreshAfterHold) return;
        refreshAfterHold = false;
        Dispatcher.BeginInvoke(() => DataChanged(), DispatcherPriority.Background);
    }

    /// Esc while something is held: it goes back, and the button let go does nothing.
    private bool CancelHold()
    {
        if (hold is not { Cancelled: false } h) return false;
        h.Cancelled = true;
        Unlift(h);
        return true;
    }

    /// QA: the home's columns (real input finds its blocks there).
    public HomeColumns HomeForQa => homeGrid;

    /// QA: home block `key` picked up (`card`: hidden block `key`'s tile in the drawer; `part`: it alone, out of the token
    /// blocks drawn as one) and held over a point of the list as it shows (`fx`, `fy`: fractions of its width and height),
    /// as the mouse does it.
    public void HoldForQa(string key, bool card, double fx, double fy, bool part = false)
    {
        var block = card ? null : BlockOf(key);
        FrameworkElement? source = card ? drawer?.Row.Tiles.FirstOrDefault(t => t.Id == key) : block is null ? null : BoxOf(block);
        if (source is null) return;
        if (hold is { } before) Unlift(before); // held over another point
        var alone = part ? PartOf(block!, key) : null;
        var grab = new Point(60, 14);
        hold = new Hold { Source = source, Key = alone is null ? block?.Key ?? key : key, Block = card || alone is not null ? null : source, Part = alone, From = (alone ?? source).TranslatePoint(grab, homeGrid), Grab = grab };
        if (block is not null && alone is null) hold.Keys = block.Keys;
        Lift(hold);
        HoldOver(hold, scroll.TranslatePoint(new Point(scroll.ActualWidth * fx, scroll.ActualHeight * fy), homeGrid));
        Aim(hold);
    }

    /// QA: the picture of what is held out of the launcher.
    internal void HoldByForQa(string key, string other, bool card = false, bool part = false, bool centre = false)
    {
        var target = homeGrid.Sheet!.Box(other);
        var p = homeGrid.TranslatePoint(new Point(target.Left + target.Width / 2, target.Top + (centre ? target.Height / 2 : 18)), scroll);
        HoldForQa(key, card, p.X / scroll.ActualWidth, p.Y / scroll.ActualHeight, part);
    }

    public Point? HeldAtForQa => hold is { Plate: not null } h ? h.At - (Vector)h.Grab : null;
    public HomeThrow? ThrownForQa => hold?.Thrown;

    /// QA: what is held let go where it is.
    public void DropForQa() => DropHeld();

    private void DropHeld()
    {
        if (hold is not { } h) return;
        if (h.Thrown is null && !h.Cancelled) Aim(h);
        if (!h.Cancelled) h.Thrown?.Away();
        EndHold();
        if (!h.Cancelled) Put(h);
    }
}
