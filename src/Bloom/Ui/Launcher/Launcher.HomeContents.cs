using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// What the blocks show while the home is edited. Their plates are there with the hand or on their way (HomeColumns), and cut what
/// was made for another size; the contents of one block in a frame are made anew for the size it has by then: of those that wait the
/// one that has waited longest, of several the nearest to the hand. What takes too long for a frame waits while a line is pulled,
/// until the hand rests or lets go. What is made for its place then stays as it is.
internal sealed partial class Launcher
{
    /// Contents that take longer than this, in ms, are too much for every frame of a pull. A hand that has stayed where it is for so
    /// long, in seconds, rests.
    private const double AtOnceMs = 4, RestsAfter = 0.045;

    /// When each block had its turn, and how long its contents took the last two times, in ms: one slow frame alone says little.
    private readonly Dictionary<string, int> turns = [];
    private readonly Dictionary<string, (double Last, double Before)> took = [];
    private int turnNow;
    private Point nearTo; // where the hand was last
    private bool madeAnew; // the marks on the blocks are of contents that are gone

    private bool TooSlow(string key) => took.TryGetValue(key, out var ms) && Math.Min(ms.Last, ms.Before) > AtOnceMs;

    /// The next block gets contents for the place it has in the home that is shown. `pulls`: a line is on its way, which those that
    /// are too slow for it do not hold up. False: none waits for them.
    private bool MakeNext(Point hand, bool pulls = false)
    {
        nearTo = hand;
        if (NextWaiting(pulls) is not (var at, var section, var spot))
        {
            if (!pulls) turns.Clear();
            return false;
        }
        string key = home![at].HomeKey!;
        var clock = Stopwatch.StartNew();
        home[at] = MakeContents(home[at], section, BlockKey(section, spot));
        IndexHome();
        UpdateLayout();
        took[key] = (clock.Elapsed.TotalMilliseconds, took.TryGetValue(key, out var ms) ? ms.Last : double.PositiveInfinity);
        turns[key] = ++turnNow;
        madeAnew = true;
        return true;
    }

    private (int At, Section Section, HomeSpot Spot)? NextWaiting(bool pulls)
    {
        if (home is null || homeGrid.Sheet is not { } sheet) return null;
        (int At, Section Section, HomeSpot Spot)? next = null;
        (int Turn, double Away) first = default;
        for (int i = 0; i < home.Count; i++)
        {
            string key = home[i].HomeKey!;
            if (homeGrid.PlaceName(key) is not { } name || pulls && TooSlow(key)) continue;
            var (section, spot) = sheet.Contents(key, name, homeGrid.Planned);
            if (spot.Like(home[i].Key.Spot)) continue;
            var order = (turns.GetValueOrDefault(key), AwayFrom(homeGrid.PreviewBox(name), nearTo));
            if (next is null || order.CompareTo(first) < 0) (next, first) = ((i, section, spot), order);
        }
        return next;
    }

    private static double AwayFrom(Rect box, Point p) =>
        new Vector(Math.Max(0, Math.Max(box.Left - p.X, p.X - box.Right)), Math.Max(0, Math.Max(box.Top - p.Y, p.Y - box.Bottom))).LengthSquared;

    /// Nothing is in the hand any more: those that still wait have their turns one after another, or all at once where nothing moves.
    private void MakeRest()
    {
        Motion.Stop(OnMakeFrame);
        if (MakesInTurn && NextWaiting(false) is not null)
        {
            Motion.Start(OnMakeFrame);
            return;
        }
        while (MakeNext(nearTo)) { }
        MarkAnew();
    }

    private bool MakesInTurn => homeGrid.Glides && homeGrid.IsVisible && Motion.Moves;

    private void OnMakeFrame(double now)
    {
        bool free = inHand is null or { GivenUp: true };
        if (free && MakeNext(nearTo) && NextWaiting(false) is not null) return;
        Motion.Stop(OnMakeFrame);
        if (free) MarkAnew(); // else letting go comes back to it
    }

    private void MarkAnew()
    {
        if (!madeAnew) return;
        madeAnew = false;
        FollowHome();
        homeGrid.InvalidateArrange(); // the marks come with the next layout
    }

    /// Block `b` with new contents on the box it has.
    private Block MakeContents(Block b, Section s, (string, HomeSpot) key)
    {
        int before = rows.Count;
        var view = MakeBlock(s, key.Item2);
        for (int k = 0; k < view.Rows; k++) view.Add(AddRow(s.Items[k]));
        var box = (Grid)b.Holder;
        box.Children.Clear();
        box.Children.Add(view);
        return b with { Key = key, Rows = rows.GetRange(before, rows.Count - before), Strip = view.Icons };
    }

    /// QA: how long block `key` takes to get contents for a width of `by` dip less, down to their layout, in ms.
    public double MakeForQa(string key, double by)
    {
        int at = home!.FindIndex(b => b.HomeKey == key);
        var (section, spot) = homeGrid.Sheet!.Contents(key, key, null);
        var clock = Stopwatch.StartNew();
        home[at] = MakeContents(home[at], section, BlockKey(section, spot with { Wide = spot.Wide - by }));
        IndexHome();
        UpdateLayout();
        return clock.Elapsed.TotalMilliseconds;
    }
}
