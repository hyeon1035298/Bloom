using System;

namespace Bloom.Board.Core;

/// A copy of a card that stands on its own: every path that duplicates a card goes through Of, so what must not be
/// shared between the original and the copy is cut in one place.
internal static class BoardItemCopy
{
    /// `source` copied with a new id, made now, not deleted and not pinned. A Markdown copy starts unlinked and not
    /// taken (two cards writing one .md file would overwrite each other); a live card's copy gets its own surface id,
    /// so an agent's later update reaches only the original. Place and order stay the source's for the caller to move.
    public static BoardItem Of(BoardItem source, long nowUtcMs)
    {
        ArgumentNullException.ThrowIfNull(source);
        var copy = BoardJson.Clone(source);
        copy.Id = BoardOpFactory.NewId();
        copy.Locked = false;
        copy.CreatedAt = nowUtcMs;
        copy.UpdatedAt = nowUtcMs;
        copy.DeletedAt = null;
        if (copy.Markdown is { } markdown)
        {
            markdown.LinkedMdPath = null;
            markdown.EditingBy = null;
        }
        if (copy.Ui is { } ui) ui.SurfaceId = BoardOpFactory.NewId();
        return copy;
    }
}
