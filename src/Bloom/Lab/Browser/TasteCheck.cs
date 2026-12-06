using System.Collections.Generic;

namespace Bloom.Lab;

/// The gate a taste canvas passes before it is done: `Problems` are fixed first (they include the console errors, as
/// "Console: ..."), `Warnings` are looked at, `Shots` hold each item alone at 2x.
internal sealed record TasteCheck(
    string Title,
    int Items,
    IReadOnlyList<string> Problems,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> ConsoleErrors,
    IReadOnlyList<string> Shots)
{
    public bool Passed => Problems.Count == 0;
}
