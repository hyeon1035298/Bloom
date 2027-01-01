using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Bloom.Addons;
using Bloom.Core;

namespace Bloom.Ui;

/// What Ctrl+Z in the settings window takes back, the last change first. A step is the settings one change moved, Bloom's
/// own and the add-ons', however many: only they go back, and of a list only the entries it put in or took out, so what
/// was set elsewhere meanwhile stays. Settings.Outside makes no step. Forgotten with the window.
internal sealed class SettingsHistory(Func<IEnumerable<(AddonValues values, IEnumerable<string> keys)>> addons)
{
    /// Changes of one line closer together than this are one step (an arrow key held, a slider moved by the wheel).
    private static readonly TimeSpan Run = TimeSpan.FromMilliseconds(800);

    private const int Most = 200;

    /// The line a change was made on, by its page, group and name.
    public sealed record Place(string Page, string Group, string Line);

    /// The settings at one moment.
    public sealed record State(JsonObject Own, IReadOnlyList<(AddonValues Values, IReadOnlyDictionary<string, JsonNode?> Set)> Addons);

    /// `Again` applies the value from before as its line does; without a Before it is all that takes the step back.
    private sealed record Step(Place At, State? Before, State? After, Action? Again);

    private readonly List<Step> steps = [];
    private DateTime last;

    /// A step was added or taken back.
    public event Action? Stepped;

    public bool Any => steps.Count > 0;

    public State Now() => new(Settings.Written(), [.. addons().Select(a => (a.values, a.values.Save(a.keys)))]);

    /// Runs a change of the line `at`, which can be taken back when it moved a setting. `again`: sets the line to what it
    /// had as the line itself does, so that what follows the value follows. `alone`: a step of its own however soon it
    /// comes after another of the line (a switch turned twice).
    public void Change(Place at, Action change, Action? again = null, bool alone = false)
    {
        var before = Now();
        change();
        Moved(at, before, again, alone);
    }

    /// The same for a change that is done, from `before` to now.
    public void Moved(Place at, State before, Action? again = null, bool alone = false)
    {
        var after = Now();
        if (!Differ(before, after)) return;
        if (!alone && DateTime.UtcNow - last < Run && steps.Count > 0 && steps[^1] is { Before: { } first } step && step.At == at)
        {
            if (Differ(first, after)) steps[^1] = step with { After = after };
            else steps.RemoveAt(steps.Count - 1); // back where the run began
        }
        else Push(new Step(at, before, after, again));
        last = alone ? default : DateTime.UtcNow;
        Stepped?.Invoke();
    }

    /// A change of something that is kept outside the settings was made; `undo` takes it back.
    public void Did(Place at, Action undo)
    {
        Push(new Step(at, null, null, undo));
        last = default;
        Stepped?.Invoke();
    }

    /// Takes the last change back; the line it was made on, null when there is none.
    public Place? Undo()
    {
        if (steps.Count == 0) return null;
        var step = steps[^1];
        steps.RemoveAt(steps.Count - 1);
        last = default;
        var now = step.Before is null ? null : Now();
        // The line goes first, while the settings are still as it left them: some apply nothing for a value that is
        // there already. Then what it leaves differing, such as a value that was not set and showed as its default.
        step.Again?.Invoke();
        if (now is not null) PutBack(step.Before!, step.After!, now);
        Settings.Save();
        Stepped?.Invoke();
        return step.At;
    }

    private void Push(Step step)
    {
        steps.Add(step);
        if (steps.Count > Most) steps.RemoveAt(0);
    }

    private static HashSet<string> MovedKeys(JsonObject a, JsonObject b) =>
        a.Concat(b).Select(p => p.Key).Where(k => !JsonNode.DeepEquals(a[k], b[k])).ToHashSet(StringComparer.Ordinal);

    /// The add-ons' values that differ between the two, each as `a` has it.
    private static IEnumerable<(AddonValues values, Dictionary<string, JsonNode?> was)> MovedValues(State a, State b) =>
        from x in a.Addons
        from y in b.Addons
        where ReferenceEquals(x.Values, y.Values)
        let was = x.Set.Where(p => !JsonNode.DeepEquals(p.Value, y.Set.GetValueOrDefault(p.Key))).ToDictionary(p => p.Key, p => p.Value)
        where was.Count > 0
        select (x.Values, was);

    private static bool Differ(State a, State b) => MovedKeys(a.Own, b.Own).Count > 0 || MovedValues(a, b).Any();

    /// The settings that went from `to` to `from`, as they were; what of them has changed again since (`now`) stays.
    private static void PutBack(State to, State from, State now)
    {
        Settings.Restore((JsonObject)Without(to.Own, from.Own, now.Own)!, MovedKeys(to.Own, from.Own));
        foreach (var (values, was) in MovedValues(to, from))
        {
            JsonNode? In(State s, string key) => s.Addons.FirstOrDefault(a => ReferenceEquals(a.Values, values)).Set?.GetValueOrDefault(key);
            values.Restore(was.ToDictionary(p => p.Key, p => Without(p.Value, In(from, p.Key), In(now, p.Key))));
        }
    }

    /// `now` without the change from `was` to `then`. Where it has changed since, an object gets back the fields that
    /// moved, a list the entries that went and loses those that came; anything else goes back whole.
    private static JsonNode? Without(JsonNode? was, JsonNode? then, JsonNode? now)
    {
        if (JsonNode.DeepEquals(now, then)) return was?.DeepClone();
        if (was is JsonObject wasFields && then is JsonObject thenFields && now is JsonObject)
        {
            var fields = (JsonObject)now.DeepClone();
            foreach (string key in MovedKeys(wasFields, thenFields))
                if (Without(wasFields[key], thenFields[key], now[key]) is { } value) fields[key] = value;
                else fields.Remove(key);
            return fields;
        }
        if (was is JsonArray before && then is JsonArray after && now is JsonArray list)
        {
            static bool In(JsonArray of, JsonNode? x) => of.Any(y => JsonNode.DeepEquals(x, y));
            var entries = list.Where(x => In(before, x) || !In(after, x)).ToList();
            for (int i = 0; i < before.Count; i++)
                if (!In(after, before[i]) && !In(list, before[i])) entries.Insert(Math.Min(i, entries.Count), before[i]);
            return new JsonArray([.. entries.Select(x => x?.DeepClone())]);
        }
        return was?.DeepClone();
    }
}
