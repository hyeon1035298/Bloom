using System.Collections.Generic;

namespace Bloom.Board.OpenUi;

/// A statement as the splitter found it: the name, the kind of token that named it, the expression's tokens, and its
/// span in the source (from the name to the newline or end that closed it).
internal sealed record OpenUiRawStatement(string Id, OpenUiTokenKind IdKind, IReadOnlyList<OpenUiToken> Tokens, int Start, int End);
