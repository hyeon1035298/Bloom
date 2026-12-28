using System;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.Board.App;

/// Files or a picture on their way onto a board: copied in on a worker, then their cards placed on the thread that took
/// them in (the UI's), once.
internal sealed class BoardArrival
{
    private readonly Task copying;
    private readonly Action place;
    private bool placed;

    /// `place` puts the cards of what `copying` has copied so far on the board.
    public BoardArrival(Task copying, Action place)
    {
        this.copying = copying;
        this.place = place;
        Done = FinishAsync();
    }

    /// Ends once the cards are on the board, or could not be placed. Never fails.
    public Task Done { get; }

    /// The cards placed now, for a thread that will not be free for the end of the copying: that gets `most` first, and
    /// what it has not copied by then is left out.
    public void PlaceWithin(TimeSpan most)
    {
        if (placed) return;
        Task.WaitAny([copying], most);
        Place();
    }

    private async Task FinishAsync()
    {
        try
        {
            await copying;
        }
        catch (Exception e)
        {
            Log.Error("board arrival", e);
        }
        Place();
    }

    private void Place()
    {
        if (placed) return;
        placed = true;
        try
        {
            place();
        }
        catch (Exception e)
        {
            Log.Error("board arrival", e);
        }
    }
}
