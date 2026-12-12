using System;
using System.Collections.Generic;
using Bloom.Board.Core;

namespace Bloom.Board.App;

/// The one rule for where a new live card goes, which board_ui's write (BoardUiSurfaces) and the board AI's draft card
/// (BoardAiDrafts) both call, so a draft stands where its card will land. Pure: it reads the board and writes nothing.
internal static class BoardUiPlace
{
    /// The spot of a new live card on `doc`: `w` wide (else BoardUiSurfaces.DefaultWidth); inside frame `frameId` at its
    /// next free cell when one is named, else 48 to the right of everything on the board with its top on the topmost
    /// thing ((0, 0) on an empty board); `x` and `y` each replace their own axis. The spots in `held` (other drafts of the
    /// same turn) count as taken. Null when `frameId` names no frame of the board (the write refuses such a call).
    public static BoardUiSpot? Resolve(BoardDoc doc, double? x, double? y, double? w, string? frameId, IReadOnlyList<BoardUiSpot> held)
    {
        ArgumentNullException.ThrowIfNull(doc);
        ArgumentNullException.ThrowIfNull(held);
        BoardFrame? frame = null;
        if (frameId is not null && (frame = doc.Frames.Find(f => f.Id == frameId)) is null) return null;
        double width = w ?? BoardUiSurfaces.DefaultWidth;
        var (nextX, nextY) = new BoardPlacement(doc, held).Next(width, BoardUiSurfaces.DefaultHeight, frame);
        return new BoardUiSpot(x ?? nextX, y ?? nextY, width, frame?.Id);
    }
}
