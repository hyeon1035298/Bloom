using System;
using System.Collections.Generic;
using Bloom.Board.Core;
using Bloom.Lab;

namespace Bloom.Board.App;

/// A lab session as the board's pickers list it.
internal sealed record BoardLabSessionInfo(string Id, LabKind Kind, string Title, DateTime Created, string Status, int ResultCount);

/// 디자인 실험실 and the boards: experiments started from cards, their state on a lab AI task card, and a session's
/// results placed as a framed bundle of cards. UI thread.
internal sealed class BoardLabBridge : IDisposable
{
    public BoardLabBridge(BoardManager manager, BoardManagerOptions options)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(options);
    }

    /// Sessions with at least one result, newest first.
    public IReadOnlyList<BoardLabSessionInfo> Finished() => [];

    /// True when `item` can be an input of `kind`.
    public bool Takes(LabKind kind, BoardItem item) => false;

    /// `kind` started with the cards' files; its lab AI task card placed beside them → that card's id, null when none
    /// of the cards could go.
    public string? StartFromCards(string boardId, LabKind kind, IReadOnlyList<string> itemIds) => null;

    /// The session's results as a framed bundle with its top-left at (x, y) (null: the next free place), one Ctrl+Z
    /// step → the ids placed, the frame's first; empty when there is nothing to place.
    public IReadOnlyList<string> PlaceSession(string boardId, string sessionId, double? x = null, double? y = null) => [];

    /// The session's screen in the lab.
    public void OpenSession(string sessionId)
    {
    }

    public void Dispose()
    {
    }
}
