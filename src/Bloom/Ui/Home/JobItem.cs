using Bloom.Search;

namespace Bloom.Ui;

/// A job of the home's AI 작업 block: what its row runs, the name of the tool at work on it, and whether it `Waits` for the
/// user.
internal sealed record JobItem(ResultItem Item, string Tool, bool Waits);
