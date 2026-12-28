using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Bloom.Board.App;

/// What is still on its way onto a board: files dropped or a picture pasted, copied in the background before their
/// cards are placed. A board is not closed or deleted before they are on it.
internal sealed partial class BoardManager
{
    private readonly Dictionary<string, List<BoardArrival>> arrivals = new(StringComparer.Ordinal);

    internal void Expect(string boardId, BoardArrival arrival)
    {
        if (arrival.Done.IsCompleted) return;
        lock (gate)
        {
            if (!arrivals.TryGetValue(boardId, out var waiting)) arrivals[boardId] = waiting = [];
            waiting.RemoveAll(a => a.Done.IsCompleted);
            waiting.Add(arrival);
        }
    }

    /// Ends when nothing is on its way onto the board, at once when nothing was.
    internal async Task ArrivalsAsync(string boardId)
    {
        while (true)
        {
            Task[] waiting;
            lock (gate)
            {
                if (!arrivals.TryGetValue(boardId, out var known)) return;
                known.RemoveAll(a => a.Done.IsCompleted);
                if (known.Count == 0)
                {
                    arrivals.Remove(boardId);
                    return;
                }
                waiting = [.. known.Select(a => a.Done)];
            }
            await Task.WhenAll(waiting).ConfigureAwait(false);
        }
    }

    /// Bloom is ending and holds the UI thread, which the cards are placed on: everything on its way is placed now, on
    /// every board. The copying gets `most` in all; the files it has not copied by then are left out. UI thread.
    internal void PlaceArrivals(TimeSpan most)
    {
        List<BoardArrival> waiting;
        lock (gate) waiting = [.. arrivals.Values.SelectMany(a => a)];
        long until = Environment.TickCount64 + (long)most.TotalMilliseconds;
        foreach (var arrival in waiting)
            arrival.PlaceWithin(TimeSpan.FromMilliseconds(Math.Max(0, until - Environment.TickCount64)));
    }
}
