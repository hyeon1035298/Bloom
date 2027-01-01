using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Core;

/// Editing keeps both ends of each step. Undo and redo restore the page that was seen, without solving the move a
/// second time, and replay only the part outside the page (a favourite moved or an account named).
internal static class HomeHistory
{
    private const int Most = 200;
    private const long RunMs = 1000;

    private sealed record Point(int Width, PreviousHome? Previous, bool Trying, HomeKept? Plan, HomeBook.Book Book, HomeState First);

    private sealed record Change(Point From, Point To, string? Block, Action? Back, Action? Again, string? Run, long At);

    private static readonly List<Change> steps = [], ahead = [];
    private static HomeState? left;

    public static HomeState? Start { get; private set; }
    public static PreviousHome? Previous { get; private set; }
    public static bool Trying { get; set; }
    public static bool StartTrying { get; private set; }
    public static bool Any => steps.Count > 0;
    public static bool CanRedo => ahead.Count > 0;

    /// What the saved page cannot hold of the home as it stands in this edit, such as the size a block had in a narrow place.
    public static HomeKept? Plan { get; set; }

    public static int StartWidth
    {
        get
        {
            int width = Settings.Current.Width;
            for (int i = steps.Count - 1; i >= 0 && steps[i].To.Width == width; i--) width = steps[i].From.Width;
            return width;
        }
    }

    public static void Begin()
    {
        Trying = false;
        Find();
    }

    private static void Find()
    {
        steps.Clear();
        ahead.Clear();
        Plan = null;
        StartTrying = Trying;
        Start = left = HomeState.Now();
        if (HomeBook.Previous is { } kept && kept.State().Same(Start)) HomeBook.Previous = null;
        Previous = HomeBook.Previous;
    }

    public static void Turned()
    {
        if (left is null) return;
        Plan = null;
        Trying = StartTrying = false;
        Previous = HomeBook.Previous;
        Start = left = HomeState.Now();
    }

    public static void End()
    {
        steps.Clear();
        ahead.Clear();
        Start = left = null;
        Plan = null;
        Previous = null;
    }

    /// A change from outside the editing (settings open beside the launcher) must survive a later undo.
    public static void Follow()
    {
        if (left is { } was && !was.Same(HomeState.Now())) Find();
    }

    /// A change the page takes on by itself during an edit is no step, and must not look like one from outside.
    public static void Adopt(Action change)
    {
        change();
        if (left is null) return;
        if (HomeBook.At != 0) HomeBook.Save();
        left = HomeState.Now();
    }

    private static Point Here(HomeState state) => new(Settings.Current.Width, HomeBook.Previous, Trying, Plan, HomeBook.Kept, HomeBook.At == 0 ? state : HomeState.First());

    /// Repeated nudges of the same block by the same key count as one move.
    public static void Step(string? block, Action change, Action? back = null, string? run = null)
    {
        Follow();
        if (left is not { } before)
        {
            change();
            HomeBook.Save();
            return;
        }
        var from = Here(before);
        change();
        if (HomeBook.At != 0 && !before.Same(HomeState.Now())) HomeBook.Save();
        var to = Here(left = HomeState.Now());
        if (back is null && before.Same(left) && from.Width == to.Width && ReferenceEquals(from.Book, to.Book)) return;
        long now = Environment.TickCount64;
        if (run is not null && back is null && ahead.Count == 0 && steps.Count > 0
            && steps[^1] is { } old && old.Run == run && old.Block == block && old.To.Book.Chosen == from.Book.Chosen && now - old.At <= RunMs)
        {
            steps[^1] = old with { To = to, At = now };
            return;
        }
        ahead.Clear();
        steps.Add(new Change(from, to, block, back, back is null ? null : change, run, now));
        if (steps.Count > Most) steps.RemoveAt(0);
    }

    public static bool Undo(out string? block) => Go(false, out block);
    public static bool Redo(out string? block) => Go(true, out block);

    private static bool Go(bool forward, out string? block)
    {
        Follow();
        block = null;
        var source = forward ? ahead : steps;
        if (source.Count == 0) return false;
        var step = source[^1];
        var (from, to) = forward ? (step.From, step.To) : (step.To, step.From);
        int was = HomeBook.At;
        bool across = from.Book.Others != to.Book.Others && !to.First.Same(from.First);
        if (across)
        {
            bool receive = to.First.Blocks.Count(w => w.On) > from.First.Blocks.Count(w => w.On);
            if (!HomeBook.MoveAcross(to.Book, to.First, from.First, receive)) return false;
        }
        else if (!HomeBook.Restore(to.Book)) return false;
        // A launcher widened by the user after the step keeps that width.
        if (Settings.Current.Width == from.Width) Settings.Current.Width = to.Width;
        if (!across) to.First.PutFirst();
        if (HomeBook.At == 0) HomeBook.Previous = to.Previous;
        if (was != HomeBook.At) Turned();
        (Trying, Plan) = (to.Trying, to.Plan);
        (forward ? step.Again : step.Back)?.Invoke();
        left = HomeState.Now();
        source.RemoveAt(source.Count - 1);
        (forward ? steps : ahead).Add(step);
        block = step.Block;
        return true;
    }
}
