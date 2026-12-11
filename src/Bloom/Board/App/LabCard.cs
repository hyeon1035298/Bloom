using Bloom.Board.Core;

namespace Bloom.Board.App;

/// One card of a lab session's bundle: the card (payload and size set, not placed yet) and the result it comes from
/// (Key: the result's path relative to the session folder).
internal sealed record LabCard(string Key, BoardItem Item);
