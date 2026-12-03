using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Ai;

/// One setting a T3 model takes (an option of orchestrator_capabilities): its id, the values it takes, and the one T3
/// uses when none is picked (null: T3 names none).
internal sealed record T3Option(string Id, List<string> Values, string? Default);

/// A model a T3 provider instance runs: T3's id for it, its label, its options.
internal sealed record T3CatalogModel(string Id, string? Label, List<T3Option> Options);

/// A provider instance of T3's: its id, its driver (claudeAgent, codex, antigravity…), its name, whether T3 has it
/// turned on, and the models it lists.
internal sealed record T3Provider(string Instance, string Driver, string Name, bool Enabled, List<T3CatalogModel> Models);

/// A model's reasoning level as the chat offers it: the option's id (each driver names it its own way), the levels,
/// and the one the thread runs with now (else T3's default; null when neither is known).
internal sealed record T3Effort(string OptionId, IReadOnlyList<string> Values, string? Current);

/// What T3 says it can run (orchestrator_capabilities), read once and kept for the window's life: T3 lists a short
/// list of each instance's models (its favourites and defaults) and finds the others by search, so a search's
/// models are added to what was read.
internal sealed class T3Catalog(List<T3Provider> providers)
{
    /// The option that sets a model's reasoning level, by driver: claudeAgent and the ACP ones `effort`, codex
    /// `reasoningEffort`, antigravity `thought_level`.
    internal static readonly string[] EffortIds = { "effort", "reasoningEffort", "thought_level" };

    public IReadOnlyList<T3Provider> Providers => providers;

    public T3Provider? Instance(string instance) => providers.FirstOrDefault(p => p.Instance == instance);

    public T3CatalogModel? Find(string instance, string model) => Instance(instance)?.Models.FirstOrDefault(m => m.Id == model);

    /// The reasoning-level option of a model (the first of EffortIds it takes, with levels to pick); null when it takes none.
    public static T3Option? EffortOf(T3CatalogModel model) => model.Options.FirstOrDefault(o => Array.IndexOf(EffortIds, o.Id) >= 0 && o.Values.Count > 0);

    /// This catalog with the models `more` lists added to their instances (and instances it didn't have).
    public T3Catalog With(T3Catalog more)
    {
        var merged = providers.Select(p => p with { Models = new List<T3CatalogModel>(p.Models) }).ToList();
        foreach (var p in more.Providers)
        {
            int at = merged.FindIndex(x => x.Instance == p.Instance);
            if (at < 0)
            {
                merged.Add(p);
                continue;
            }
            foreach (var m in p.Models)
                if (merged[at].Models.All(x => x.Id != m.Id)) merged[at].Models.Add(m);
        }
        return new T3Catalog(merged);
    }
}
