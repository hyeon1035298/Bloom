using System;
using System.Windows;

namespace Bloom.Core;

/// A block or a plate from the press to the let-go: the home shown for it, asked once for every frame that is drawn. `press`:
/// where it was taken, in the measures of HomeBox, and `start`: when, in ms. `stacked`: what the blocks of the kept home can be
/// with it in the place of a block; null: it cannot go on top of that.
internal sealed class HomeHand(HomeHeld held, Point press, double start, Func<string, HomeFit?> stacked)
{
    /// Faster than this, in dip a second, the pointer is on its way and means nothing. A place beside a block makes every column
    /// narrower, so it has to go slower for one. Still for so many ms, it is at rest.
    public const double Fast = 700, Slow = 250, Rest = 45;

    /// A new place holds until the pointer has gone on so many dip. Within the greater distance from where it was taken a block
    /// goes back to its old place.
    public const double Hold = 12, Back = 28;

    /// How many ms over the middle of a block until what is held would go on top of it.
    public const double Dwell = 160;

    /// What the speed is averaged over, in ms, and what is no movement, in dip.
    private const double Average = 40, Still = .25;

    private readonly Point taken = press;
    private Point from = press, last = press;
    private Point? turned;
    private double moved = start, speed;
    private bool left, swings; // `swings`: nothing it passed since it was fast was shown, and it has not come to rest
    private (string Key, double Since)? over;

    public HomeHeld Held => held;

    /// The home as it is now, with what is held in its place. Let go, it is just this.
    public HomePlan Shown { get; private set; } = held.From;

    /// The place it has there; null: its old one.
    public HomeLanding? To { get; private set; }

    /// The block it would go on top of.
    public string? Over { get; private set; }

    private double Apart(Point a, Point b) => new Vector((a.X - b.X) * held.From.Fit.Track, a.Y - b.Y).Length;

    /// The pointer is at `p` at `now`, in ms. True: what is shown has changed.
    public bool Move(Point p, double now)
    {
        double went = Apart(p, last), since = now - moved;
        if (went > Still)
        {
            speed += (went / Math.Max(since, 1) * 1000 - speed) * Math.Min(1, since / Average);
            (last, moved) = (p, now);
            swings |= speed > Fast;
        }
        else if (since >= Rest) (speed, swings) = (0, false);
        return Mean(p, now);
    }

    /// What the pointer means at `p` at the speed it has. `thrown`: it lets go there on its way.
    private bool Mean(Point p, double now, bool thrown = false)
    {
        if (speed > Fast || turned is { } old && Apart(p, old) < Hold) return false;
        if (Apart(p, taken) > Back) left = true;
        else return left && Show(held.From, null, taken, null);

        var next = HomePlanAim.Seek(Shown, held, p, from);
        if (thrown && Over is null && next is { To: { Side: HomeSide.On, Keys: [var middle] } } && HomePlanAim.Beyond(Shown, held, p, from, middle) is { } beyond) next = beyond;
        if (next is { To: { Beside: true, Passing: false } } && speed > Slow) return false;
        if (next is not { To.Side: HomeSide.On } on)
        {
            over = null;
            return next is { } to ? Show(to.Home, null, to.From, to.To) : Show(Shown, null, from, To);
        }
        string key = on.To.Keys[0];
        if (over?.Key != key) over = (key, now);
        return Show(Shown, now - over.Value.Since >= Dwell && Stacked(key) is not null ? key : null, from, To);

        bool Show(HomePlan home, string? top, Point lies, HomeLanding? to)
        {
            if (home == Shown && top == Over) return false;
            if (home != Shown)
            {
                (turned, from, swings) = (p, lies, false);
                To = home == held.From || home.Stands(held.From.Boxes) ? null : to;
            }
            (Shown, Over) = (home, top);
            return true;
        }
    }

    private HomePlan? Stacked(string key) => stacked(key) is { } fit ? held.Whole.Stack(key, fit) : null;

    /// The home to keep after letting go at `p`. A hand that lets go is at rest there, so after a swing the place under it counts even if
    /// there was no time to show it, and the middle of a block, which takes a while, is above or below that. From a hand at rest it is
    /// just what is shown.
    public HomePlan Drop(Point p, double now)
    {
        Move(p, now);
        speed = 0;
        Mean(p, now, swings);
        return Over is { } key ? Stacked(key)!.Settle() : held.Narrow is null ? Shown : held.Let(To);
    }
}
