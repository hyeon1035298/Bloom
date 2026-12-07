using System;
using System.Collections.Generic;

namespace Bloom.Ai;

/// One provider instance in T3 Code's status cache (T3Usage): its id, the kind of Bloom account it can stand for
/// (claude | chatgpt), the e-mail it is signed in with (trimmed; only to match it to a Bloom account in memory, never
/// stored, logged or shown), its plan as the card names it, when T3 last checked its limits (local time), whether T3
/// could not read them, and its windows as Bloom's limit rows.
internal sealed record T3UsageInstance(string Id, string Kind, string? Email, string? Plan, DateTime Checked, bool Unavailable, List<UsageLimit> Limits)
{
    /// The e-mail stays out of the record's text, so no log line or debugger print of it carries it.
    public override string ToString() => $"T3UsageInstance {{ Id = {Id}, Kind = {Kind}, Checked = {Checked:o}, Unavailable = {Unavailable}, Limits = {Limits.Count} }}";
}
