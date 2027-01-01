using System;

namespace Bloom.Ui;

/// A model or a session as the token blocks list it (TokenRows): its AI's kind, its name with the words after or under it,
/// what it cost (`Priced`: it has a price) with its tokens under that, and all its numbers in the tooltip. `Open`: what a
/// click on it does.
internal sealed record TokenItem(string? Kind, string Name, string More, string Cost, bool Priced, string Tokens, string Tip, Action? Open = null)
{
    /// All it shows: two alike look alike (Section.WidgetKey).
    public string Key => string.Join('\u001f', Kind, Name, More, Cost, Tokens, Tip, Open is null);
}
