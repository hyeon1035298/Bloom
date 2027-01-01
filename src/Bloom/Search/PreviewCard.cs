namespace Bloom.Search;

/// A card of what is inside a result (Ui\Preview\NoteCard.cs): its row (title, time at the end, what a click does) and
/// the start of its text.
internal sealed record PreviewCard(ResultItem Item, string Body);
