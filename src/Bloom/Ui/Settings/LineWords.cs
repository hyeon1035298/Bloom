namespace Bloom.Ui;

/// What is said of a settings line beside its name. A name that says it all stands alone: `Shown`, under it, is for what a
/// line costs, what it holds now and what has to be done first; `Hover` comes with the pointer on the line; `Words` is what
/// both searches (the window's and the launcher's) read, on the page or not.
internal readonly record struct LineWords(string? Shown, string? Hover, string? Words)
{
    /// Plain words stand under the name.
    public static implicit operator LineWords(string? words) => new(words, null, words);

    /// What the line is found by beside `Words`: the short words its page has in their place.
    public string? Also => Shown == Words ? null : Shown;
}
