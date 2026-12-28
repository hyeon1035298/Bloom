namespace Bloom.Search;

/// What a view with no results says and what can be done next. Enter runs the first step.
internal sealed record EmptyWords(char Glyph, string Title, string? Reason = null, bool Working = false, params ActionItem[] Steps);
