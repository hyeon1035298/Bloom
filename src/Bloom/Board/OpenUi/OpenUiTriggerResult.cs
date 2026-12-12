using System.Collections.Generic;

namespace Bloom.Board.OpenUi;

/// What one click did, in order: the state it changed, the events for the host, and what failed (a mutation whose
/// tool is missing stops the plan there, a write past the state limit is refused).
internal sealed record OpenUiTriggerResult(IReadOnlyList<OpenUiStateWrite> Writes, IReadOnlyList<OpenUiEvent> Events, IReadOnlyList<OpenUiError> Errors);
