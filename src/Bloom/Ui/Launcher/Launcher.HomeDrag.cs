using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// A press lifts the picture of a block, which goes with the pointer. What the home makes of that is asked once for every frame
/// (HomeHand), and nothing goes into the settings until the button comes up.
/// Data that changes meanwhile refreshes the list once the drag is over. Drawn anew under the mouse, the held block lost
/// the mouse, the drag ended, and the button let go then ran the row under it (seen with real input:
/// App\Qa\Captures.HomeInput.cs); a hold that loses the mouse anyway (홈 편집 ends) leaves that release to nothing.
internal sealed partial class Launcher
{
    private HomeColumns homeGrid = new() { Background = Brushes.Transparent }; // the wheel turns between the blocks too

    /// What a press on a block, a part of one or a tile holds. `Block`: the block's box (null: a tile, its block still off, or a
    /// part).
    private sealed class Hold(object by, Func<Point> hand, Point from) : InHand(by, hand, from)
    {
        public required string Key;
        public FrameworkElement? Block;

        /// The blocks that go together, in their order: more than one for those drawn as one.
        public IReadOnlyList<string> Keys { get => field ?? [Key]; set; }

        public FrameworkElement? Part; // the one of those drawn as one that is held alone
        public Point At = from; // last held over
        public Func<bool> Ctrl = () => Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        public Point Grab; // … this far into what it lifts
        public Action? Click; // let go where it was pressed
        public SmoothBorder? Plate;
        public LiquidBevel? Lens;
        public readonly TranslateTransform Move = new();
        public HomeSheet Sheet = null!;
        public double Scroll;
        public HomeHand? Aim; // what the home makes of it; null: not to be moved in this window
        public (string With, HomePlan? Kept, HomePlan? Shown)? Swap; // Ctrl is down over this block, and the home with the two exchanged
        public string? Over; // it would go on top of this one
        public SmoothBorder? OverWord;
        public bool Out, Entered; // let go it would not be on the home; it has been over that
        public Section? Section; // what a new one shows
        public string? Remaining;
        public IReadOnlyList<string>? Group;
        public double Small = 1; // how much of its size it is drawn in …
        public MotionSpring Shrinks; // … and what it still lacks to that, since `Since`
        public double Since, Time, Later; // in seconds; `Later`: a test is so far ahead of the clock
        public Vector Speed; // of the pointer, in dip a second
        public BitmapSource? Look; // its picture as it stood, `LookSize` large (Launcher.HomeThrow.cs)
        public Size LookSize;
        public Rect Seen = Rect.Empty; // where it was seen as it was let go of, in the columns (Launcher.HomeSettle.cs)
        public HomeThrow? Thrown; // … under the mouse out of the launcher: let go now, it leaves the home

        public bool Tile => Block is null && Part is null;
    }

    private readonly EdgeScroll edgeScroll = new();

    /// So far outside the home, in dip, what is held would leave it.
    private const double Outside = 26;

    /// How large what is held is drawn: as much as gives it this area, in dip, between these parts of its size.
    private const double HeldArea = 34000, HeldLeast = 0.3, HeldMost = 0.85;

    /// What its speed is averaged over, in seconds, and the most it goes on with into its place, in dip a second.
    private const double SpeedOver = 0.04;
    internal const double SpeedMost = 2400;

    /// A lost mouse capture can leave a release over an unrelated row. Ignore it until the next press.
    private void WireHomeGrid()
    {
        WireHomeTouch();
        WirePages();
        pointedFor.Tick += (_, _) => PointedLong();
        PreviewMouseLeftButtonDown += (_, e) =>
        {
            LoseGone();
            swallowUp = false;
            if (Busy) e.Handled = true; // a finger has something
        };
        PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (!swallowUp) return;
            swallowUp = false;
            e.Handled = true;
        };
    }

    /// A hidden block's tile in the drawer: pressed and moved, its picture is held over the home; let go where it was,
    /// `click` adds its block.
    private void WireCard(FrameworkElement card, string key, Action click)
    {
        card.PreviewMouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true; // the search line keeps the focus
            Press(new Hold(card, OfMouse, e.GetPosition(homeGrid)) { Key = key, Grab = e.GetPosition(card), Click = click });
        };
        WireHold(card);
    }

    /// The press became a drag: what it holds lifts (a block onto a raised plate, a tile's picture out of the drawer). Nothing makes
    /// room yet, and the place it is taken from is its slot.
    private void Lift(Hold h)
    {
        h.Moved = true;
        h.Sheet = homeGrid.Sheet!;
        h.Scroll = scroll.VerticalOffset;
        if (h.Block is not null && h.Part is null && ChosenPlate is { } members && members.Contains(h.Key)) h.Group = members;
        if (h.Part is not null && BlockOf(h.Key) is { } joined && joined.Key == h.Key) h.Remaining = joined.Keys[1];
        var held = h.Tile || h.Part is not null ? Fresh(h) : h.Sheet.Lift(h.Group ?? [h.Key]);
        h.Time = h.Since = Now(h);
        if (held is not null) h.Aim = new HomeHand(held, InHome(h, h.From), h.Time * 1000, key => OnTop(h, key));
        ShowTools(false);
        homeGrid.Carry(h.Group ?? [h.Key], h.Remaining);
        if (h.Tile) LiftTile(h);
        else
        {
            PictureHeld(h);
            FoldDrawer(true);
            LiftPicture(h);
            if (h.Look is not null) h.Small = Math.Clamp(Math.Sqrt(HeldArea / (h.LookSize.Width * h.LookSize.Height)), HeldLeast, HeldMost);
            if (Motion.Moves) h.Shrinks = new MotionSpring(new((float)(1 - h.Small), 0, 0, 0), default, Motion.Quick);
        }
        Carry(h);
    }

    /// A tile's block, or a part without those it is drawn with, comes in as a new one.
    private HomeHeld Fresh(Hold h)
    {
        h.Section = TileSection(h.Key);
        var fit = h.Section is { } section ? h.Sheet.With(h.Key, section) : h.Sheet.Plan.Fit;
        if (h.Remaining is not { } rest) return h.Sheet.Fresh(h.Key, h.Sheet.Plan, fit);
        var own = fit;
        return h.Sheet.Fresh(h.Key, h.Sheet.Plan.Renamed(h.Key, rest), fit with { At = (key, wide) => key == rest ? h.Sheet.Fit.At(h.Key, wide) : own.At(key, wide) });
    }

    private static double Now(Hold h) => Motion.Time + h.Later;

    private static Point InHome(Hold h, Point p) =>
        new((p.X - h.Sheet.Origin.X + HomeGrid.Gap / 2) / h.Sheet.Fit.Track, p.Y - h.Sheet.Origin.Y + HomeGrid.Gap / 2);

    private static SmoothBorder Plate(Thickness margin)
    {
        var plate = new SmoothBorder { Background = Theme.P.Lifted, BorderBrush = Theme.P.PopupLine, BorderThickness = new Thickness(1), CornerRadius = Radii.Card, Margin = margin, IsHitTestVisible = false };
        plate.Lift(22, 5, 0.35);
        return plate;
    }

    /// What is held where the pointer is now: its picture is there at once, near the top or the bottom of the list that scrolls on, and
    /// the home is shown as it would be after letting go.
    private void Carry(Hold h)
    {
        var p = h.Hand();
        double now = Now(h);
        if (now > h.Time) h.Speed += ((p - h.At) / (now - h.Time) - h.Speed) * Math.Min(1, (now - h.Time) / SpeedOver);
        (h.At, h.Time) = (p, now);
        PlacePicture(h, p);
        bool was = h.Out;
        h.Out = h.Tile ? !TileOverHome(h, p) : IsOut(h, p);
        h.Entered |= !h.Out;
        if (h.Out != was && !h.Tile) Throw(h, h.Out);
        h.Thrown?.Follow(PointToScreen(homeGrid.TranslatePoint(p, this)));
        string? over = null;
        HomePlan? shown;
        if (h.Out || h.Aim is not { } aim)
        {
            edgeScroll.Stop();
            h.Swap = null;
            shown = h.Out && !h.Tile ? h.Aim?.Held.Rest : null;
        }
        else
        {
            edgeScroll.Follow(scroll, EdgeScroll.Depth(homeGrid.TranslatePoint(p, scroll).Y, scroll.ViewportHeight), () => { });
            if (CanSwap(h) && h.Ctrl())
            {
                h.Swap = Exchanged(h, aim.Held, InHome(h, p));
                shown = h.Swap?.Shown ?? aim.Held.From;
            }
            else
            {
                h.Swap = null;
                aim.Move(InHome(h, p), now * 1000);
                (shown, over) = (aim.Shown, aim.Over);
            }
        }
        homeGrid.Preview(shown, aside: over is not null);
        if (over != h.Over) MarkOver(h, over);
        if (h.OverWord is { } word) StandWord(word, homeGrid.TranslatePoint(p, list) + new Vector(WordBeside, WordBelow));
        ShowEditHint();
    }

    /// A single block can take another one's place. A plate, a part of a block and what is not on the home yet have none to give.
    private static bool CanSwap(Hold h) => h.Block is not null && h.Part is null && h.Group is not { Count: > 1 };

    /// The home with the held block and the one at `p` in each other's place; null: it is over none.
    private static (string With, HomePlan? Kept, HomePlan? Shown)? Exchanged(Hold h, HomeHeld held, Point p)
    {
        if (held.From.At(p) is not { } with || with == h.Key) return null;
        if (h.Swap is { } same && same.With == with) return same;
        var kept = HomePlanMoves.Swap(held.Whole.From, h.Key, with)?.Settle();
        return (with, kept, kept is null || held.Narrow is null ? kept : held.Narrow.Seen(kept));
    }

    /// Whether what is held at `p` would leave the home: well past its blocks, or past the launcher. The room under a short home is
    /// part of it.
    private bool IsOut(Hold h, Point p)
    {
        if (h.Look is null) return false;
        var home = new Rect(h.Sheet.Origin.X, h.Sheet.Origin.Y, HomeGrid.Wide(HomeGrid.Tracks, h.Sheet.Fit.Track),
            Math.Max(homeGrid.ActualHeight, scroll.TranslatePoint(new Point(0, scroll.ViewportHeight), homeGrid).Y));
        home.Inflate(Outside, Outside);
        var room = new Rect(layout.RenderSize);
        room.Inflate(ThrowFrom, ThrowFrom);
        return !home.Contains(p) || !room.Contains(homeGrid.TranslatePoint(p, layout));
    }

    /// What letting go where it is does; null: nothing.
    private Action? Put(Hold h)
    {
        if (!h.Moved) return h.Click;
        Carry(h);
        if (h.Out)
        {
            if (h.Tile) return null;
            h.Thrown?.Away();
            return () => TakeOff(h.Group is { Count: > 1 } group ? [.. group.SelectMany(KeysOf)] : h.Keys);
        }
        if (h.Aim is not { } aim) return null;
        bool swap = CanSwap(h) && h.Ctrl();
        var home = swap ? h.Swap?.Kept : aim.Drop(InHome(h, h.At), h.Time * 1000);
        if (home is null) return null;
        if (!swap && aim.Over is { } over) return () => StackOn(h.Sheet, h.Key, over, home);
        if (h.Tile) return aim.To is null ? null : () => AddBlock(h.Sheet, h.Key, home); // no place was shown for it
        if (home == aim.Held.Whole.From) return null;
        return () =>
        {
            if (h.Group is null) ComeFromHand(h, h.Key);
            if (h.Part is null) ChangeHome(h.Sheet, h.Key, home);
            else
            {
                EditStep(h.Key, () => h.Sheet.Keep(home, separate: h.Key));
                chosen = (h.Key, false);
                Refresh(true);
            }
            BringFromUnder();
        };
    }

    private void Unlift(Hold h)
    {
        if (!h.Moved) return;
        if (h.Over is not null) MarkOver(h, null);
        h.Thrown?.Leave();
        ShowTools(true);
        h.Seen = SeenHeld(h);
        h.Lens?.Detach();
        h.Lens = null;
        homeGrid.Carry([]);
        if (h.GivenUp)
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
                // Each as far into the picture as it is into the plate.
                var all = members.Select(h.Sheet.Box).Aggregate(Rect.Union);
                double part = h.Seen.Width / all.Width;
                foreach (string key in members)
                    if (h.Sheet.Box(key) is var box)
                        homeGrid.ComeFrom(key, new Rect(h.Seen.X + (box.X - all.X) * part, h.Seen.Y + (box.Y - all.Y) * part, box.Width * part, box.Height * part), speed: h.Speed, whole: true);
            }
            else if (h.Block is not null) ComeFromHand(h, h.Key);
        }
        ShowEditHint();
    }

    /// Block `key` goes to its place from the hand, as fast as that was.
    private void ComeFromHand(Hold h, string key)
    {
        if (h.Seen.IsEmpty) return;
        var speed = h.Speed.Length > SpeedMost ? h.Speed * (SpeedMost / h.Speed.Length) : h.Speed;
        homeGrid.ComeFrom(key, h.Seen, speed: h.Tile || h.GivenUp ? default : speed, whole: !h.Tile);
    }

    /// QA: the home's columns (real input finds its blocks there).
    public HomeColumns HomeForQa => homeGrid;

    /// QA: home block `key` picked up (`card`: hidden block `key`'s tile in the drawer; `part`: it alone, out of the token
    /// blocks drawn as one) and held over a point of the list as it shows (`fx`, `fy`: fractions of its width and height),
    /// as the mouse does it.
    public void HoldForQa(string key, bool card, double fx, double fy, bool part = false, bool ctrl = false)
    {
        var block = card ? null : BlockOf(key);
        FrameworkElement? source = card ? drawer?.Row.Tiles.FirstOrDefault(t => t.Id == key) : block is null ? null : BoxOf(block);
        if (source is null) return;
        EmptyHand(); // held over another point
        var alone = part ? PartOf(block!, key) : null;
        var grab = new Point(60, 14);
        var from = (alone ?? source).TranslatePoint(grab, homeGrid);
        heldForQa = from;
        var hold = new Hold(source, () => heldForQa, from) { Key = alone is null ? block?.Key ?? key : key, Block = card || alone is not null ? null : source, Part = alone, Ctrl = () => ctrl, Grab = grab };
        if (block is not null && alone is null) hold.Keys = block.Keys;
        Take(hold);
        Lift(hold);
        heldForQa = scroll.TranslatePoint(new Point(scroll.ActualWidth * fx, scroll.ActualHeight * fy), homeGrid);
        StayForQa();
    }

    private Point heldForQa;

    /// QA: the hand goes on to a point of the columns, and what it holds follows with the next frame.
    public void CarryForQa(Point at) => heldForQa = at;

    /// QA: what is held stays where it is until the home has made of it what it will.
    private void StayForQa()
    {
        if (HeldBlock is not { Moved: true } h) return;
        Carry(h);
        foreach (double ms in new[] { HomeHand.Rest, HomeHand.Rest, HomeHand.Dwell })
        {
            h.Later += (ms + 1) / 1000;
            Carry(h);
        }
    }

    /// QA: the same over another block, or at a point of the columns.
    internal void HoldByForQa(string key, string other, bool card = false, bool part = false, bool centre = false, Point? at = null, bool ctrl = false)
    {
        var target = homeGrid.Sheet!.Box(other);
        var p = homeGrid.TranslatePoint(at ?? new Point(target.Left + target.Width / 2, target.Top + (centre ? target.Height / 2 : 18)), scroll);
        HoldForQa(key, card, p.X / scroll.ActualWidth, p.Y / scroll.ActualHeight, part, ctrl);
    }

    /// QA: where the picture of what is held is seen, and that of it out of the launcher.
    public Point? HeldAtForQa => HeldBlock is { Plate: not null } h ? SeenHeld(h).Location : null;
    public HomeThrow? ThrownForQa => HeldBlock?.Thrown;

    /// QA: the block it would go on top of.
    public string? OverForQa => HeldBlock?.Over;

    /// QA: what is held let go where it is.
    public void DropForQa() => LetGo();
}
