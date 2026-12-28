using Bloom.Board.Core;

namespace Bloom.Board.App;

/// A board just deleted, as it takes to bring it back: its line in the index, and the folder it was moved to in the
/// trash (null for a board in a folder the user picked, which is only taken off the list).
internal sealed record BoardTrashed(BoardIndexEntry Entry, string? Folder);
