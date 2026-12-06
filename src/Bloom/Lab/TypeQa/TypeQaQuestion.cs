using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Lab;

/// One fixed type-qa question as the engine gives it (`questions <mode> --json`), worded exactly as the tool asks it.
/// Kind: choice (one), multi (any, none allowed), input (typed). Made, Size and Trait say when it is asked.
internal sealed record TypeQaQuestion(
    int Number,
    string Id,
    string Text,
    string Kind,
    string When,
    IReadOnlyList<string> Made,
    IReadOnlyList<string> Size,
    string? Trait,
    string? Flag,
    string? Num,
    string? Note,
    IReadOnlyList<(string A, string B)> Exclusive,
    IReadOnlyList<TypeQaOption> Options)
{
    public const string Choice = "choice", Multi = "multi", Input = "input";

    /// Whether it is asked after these answers so far: the made answer (null before it is given), the size answer and
    /// the traits picked. A condition whose answer is not given yet does not hold.
    public bool Applies(string? made, string? size, IReadOnlyCollection<string> traits)
    {
        if (Made.Count > 0 && (made is null || !Made.Contains(made, StringComparer.Ordinal))) return false;
        if (Size.Count > 0 && (size is null || !Size.Contains(size, StringComparer.Ordinal))) return false;
        return Trait is null || traits.Contains(Trait, StringComparer.Ordinal);
    }

    /// The pair of `picked` that may not be chosen together, or null.
    public (string A, string B)? Clash(IReadOnlyCollection<string> picked)
    {
        foreach (var pair in Exclusive)
            if (picked.Contains(pair.A, StringComparer.Ordinal) && picked.Contains(pair.B, StringComparer.Ordinal)) return pair;
        return null;
    }
}
