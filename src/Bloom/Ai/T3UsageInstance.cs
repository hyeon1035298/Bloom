using System;
using System.Collections.Generic;

namespace Bloom.Ai;

/// One provider instance in T3 Code's status cache (T3Usage): its id, the kind of Bloom account it can stand for
/// (claude | chatgpt | gemini, Antigravity), the e-mail it is signed in with (trimmed; only to match it to a Bloom account in memory, never
/// stored, logged or shown), its plan as the card names it, when T3 last checked its limits (local time), whether T3
/// could not read them, and its windows as Bloom's limit rows.
internal sealed record T3UsageInstance(string Id, string Kind, string? Email, string? Plan, DateTime Checked, bool Unavailable, List<UsageLimit> Limits)
{
    /// The id of the other PC's T3 environment it came from (`caches\linked\<environment>`); null for this PC's own.
    public string? Linked { get; init; }

    /// T3's name for the instance ("Claude 2"): an other-PC card's name (T3OtherPc).
    public string? DisplayName { get; init; }

    /// A model's own week or an optional third-party pool cannot fill the account's card by itself.
    public bool HasCard => !Unavailable && Limits.Exists(l => l.Model is null);

    /// The e-mail stays out of the record's text, so no log line or debugger print of it carries it.
    public override string ToString() => $"T3UsageInstance {{ Id = {Id}, Kind = {Kind}, Linked = {Linked}, Checked = {Checked:o}, Unavailable = {Unavailable}, Limits = {Limits.Count} }}";
}
