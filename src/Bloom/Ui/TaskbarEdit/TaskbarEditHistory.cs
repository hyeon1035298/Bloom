using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Bloom.Addons;
using Bloom.Ai;
using Bloom.Core;

namespace Bloom.Ui;

/// What 작업표시줄 꾸미기's 되돌리기 takes back: the settings each change moved, the add-on's and the ones of Bloom's own the
/// taskbar shows, one step a change however many settings it moved; and a folder's change by the command that undoes it.
/// Only what a change moved goes back, so what was set elsewhere meanwhile stays. Forgotten when the editing ends.
internal sealed class TaskbarEditHistory(AddonValues values, IEnumerable<string> keys)
{
    /// Changes of the same thing closer together than this are one step (a slider dragged, an arrow key held).
    private static readonly TimeSpan Run = TimeSpan.FromMilliseconds(800);

    private const int Most = 200;

    /// The change that puts a finished look on: it leaves what 지금 모양 is as it was.
    public const string Look = "look";

    private sealed record State(IReadOnlyDictionary<string, JsonNode?> Values, string Tag, string Logo, IReadOnlyDictionary<string, string?> Bars, bool? AutoHide, bool Export);

    /// The settings around one change, or the command that undoes a folder's.
    private sealed record Step(string What, State? Before, State? After, Func<Task<CommandResult>>? Undo);

    private readonly string[] keys = keys.ToArray();
    private readonly List<Step> steps = new();
    private readonly Dictionary<string, JsonNode?> found = new();
    private DateTime last;
    private bool undoing;

    public bool Any => steps.Count > 0;

    /// The settings as the editing found them, for 지금 모양.
    public void Begin()
    {
        foreach (var (key, value) in values.Save(keys)) found[key] = value;
    }

    /// Runs a change of `what`, which can be taken back when it moved anything. `alone`: a step of its own however soon it
    /// comes after or before another of the same thing (a part put on and taken off again).
    public void Change(string what, Action change, bool alone = false)
    {
        var before = Take();
        change();
        var after = Take();
        Settings.Save();
        if (Same(before, after)) return;
        if (!alone && steps.Count > 0 && steps[^1] is { Before: not null } step && step.What == what && DateTime.UtcNow - last < Run) steps[^1] = step with { After = after };
        else Push(new Step(what, before, after, null));
        last = alone ? default : DateTime.UtcNow;
        if (what != Look) Find(before, after);
    }

    /// A folder was changed by a command; `undo` sends the one that takes it back. Null: nothing does, and the ones of
    /// before may be about apps or a folder that are no longer there, so they are forgotten.
    public void Changed(Func<Task<CommandResult>>? undo)
    {
        if (undo is null) steps.RemoveAll(s => s.Undo is not null);
        else Push(new Step("", null, null, undo));
    }

    /// Takes the last change back; the answer to its command, when that is what it takes.
    public async Task<CommandResult> Undo()
    {
        var done = new CommandResult(true, null);
        if (steps.Count == 0 || undoing) return done;
        var step = steps[^1];
        steps.RemoveAt(steps.Count - 1);
        last = default;
        if (step is { Before: { } before, After: { } after })
        {
            Put(before, after);
            if (step.What != Look) Find(after, before);
        }
        if (step.Undo is null) return done;
        undoing = true;
        try
        {
            return await step.Undo();
        }
        finally
        {
            undoing = false;
        }
    }

    /// What a finished look changes, as the editing found it and as it was changed by hand since.
    public void BackToFound(IEnumerable<string> of) => values.Restore(of.Where(found.ContainsKey).ToDictionary(k => k, k => found[k]));

    /// What went from `was` to `now` is a part of 지금 모양 from here on.
    private void Find(State was, State now)
    {
        foreach (string key in Moved(was, now)) found[key] = now.Values[key];
    }

    private void Push(Step step)
    {
        steps.Add(step);
        if (steps.Count > Most) steps.RemoveAt(0);
    }

    private static IEnumerable<string> Moved(State a, State b) => a.Values.Keys.Where(k => !JsonNode.DeepEquals(a.Values[k], b.Values.GetValueOrDefault(k)));

    private static IEnumerable<string> MovedBars(State a, State b) => a.Bars.Keys.Where(id => b.Bars.TryGetValue(id, out string? bar) && bar != a.Bars[id]);

    private static bool Same(State a, State b) =>
        a.Tag == b.Tag && a.Logo == b.Logo && a.AutoHide == b.AutoHide && a.Export == b.Export && !Moved(a, b).Any() && !MovedBars(a, b).Any();

    private State Take() => new(values.Save(keys), Settings.Current.UsageTag, Settings.Current.UsageLogo,
        AiUsage.Accounts.Select(c => AiAccounts.Find(c.Id)).OfType<AiAccount>().DistinctBy(a => a.Id).ToDictionary(a => a.Id, a => a.Bar),
        TaskbarMode.ReadAutoHide(values), UsageExport.On);

    /// The settings that went from `to` to `from`, as they were.
    private void Put(State to, State from)
    {
        values.Restore(Moved(to, from).ToDictionary(k => k, k => to.Values[k]));
        if (to.Tag != from.Tag) Settings.Current.UsageTag = to.Tag;
        if (to.Logo != from.Logo) Settings.Current.UsageLogo = to.Logo;
        foreach (string id in MovedBars(to, from))
            if (AiAccounts.Find(id) is { } a) a.Bar = to.Bars[id];
        if (to.AutoHide is bool was && from.AutoHide is bool now && was != now) TaskbarMode.SetAutoHide(values, was);
        if (to.Export != from.Export) UsageExport.Set(to.Export);
        Settings.Save();
        UsageExport.Changed();
    }
}
