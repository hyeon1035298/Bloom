using System.Collections.Generic;

namespace Bloom.Board.App;

/// A lab session's results as cards: the title of the frame they go in, the cards in the order they are laid out, and
/// every result the bundle took in (Keys; a result whose file was missing is in it too, with no card).
internal sealed record LabBundle(string Title, IReadOnlyList<LabCard> Cards, IReadOnlyList<string> Keys);
