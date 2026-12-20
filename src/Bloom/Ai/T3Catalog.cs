using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Ai;

/// One setting a T3 model takes (an option of orchestrator_capabilities): its id, the values it takes, and the one T3
/// uses when none is picked (null: T3 names none).
internal sealed record T3Option(string Id, List<string> Values, string? Default, bool Boolean = false);

/// A model a T3 provider instance runs: T3's id for it, its label, its options.
internal sealed record T3CatalogModel(string Id, string? Label, List<T3Option> Options, bool Favorite = false)
{
    public string Name => DisplayName(Id, Label);

    public static string DisplayName(string id, string? label = null)
    {
        if (!string.IsNullOrWhiteSpace(label) && AiModels.T3DisplayId(label) == label) return label;
        string slug = AiModels.T3DisplayId(id);
        if (!slug.StartsWith("gpt-", StringComparison.OrdinalIgnoreCase)) return AiModels.T3Name(slug);
        string[] words = slug.Split('-');
        for (int i = 1; i < words.Length; i++)
            if (words[i].Length > 0) words[i] = char.ToUpperInvariant(words[i][0]) + words[i][1..];
        words[0] = "GPT";
        return string.Join("-", words);
    }
}

/// A provider instance of T3's: its id, its driver (claudeAgent, codex, antigravity…), its name, whether T3 has it
/// turned on, and the models it lists.
internal sealed record T3Provider(string Instance, string Driver, string Name, bool Enabled, List<T3CatalogModel> Models, int Omitted = 0)
{
    public bool ViewOnly => T3Threads.Antigravity(Driver) || T3Threads.AntigravityInstance(Instance);
    public bool Selectable => Enabled && !ViewOnly;
}

/// A model's reasoning level as the chat offers it: the option's id (each driver names it its own way), the levels,
/// and the one the thread runs with now (else T3's default; null when neither is known).
internal sealed record T3Effort(string OptionId, IReadOnlyList<string> Values, string? Current);

/// T3 has already applied each account's hidden models and order. The default list and the answers to
/// searches must remain separate: neither a previous conversation nor a search changes that list.
internal sealed class T3Catalog(List<T3Provider> providers)
{
    internal sealed record Entry(T3Provider Provider, T3CatalogModel Model)
    {
        public string Id => AiModels.T3(Provider.Instance, Model.Id);
        public string Name => Model.Name;
    }

    private readonly Dictionary<(string Instance, string Id), T3CatalogModel> selected = new();

    /// The option that sets a model's reasoning level, by driver: claudeAgent and the ACP ones `effort`, codex
    /// `reasoningEffort`, antigravity `thought_level`.
    internal static readonly string[] EffortIds = { "effort", "reasoningEffort", "reasoning_effort", "thought_level", "thinking" };

    public IReadOnlyList<T3Provider> Providers => providers;

    public T3Provider? Instance(string instance) => providers.FirstOrDefault(p => p.Instance == instance);

    public T3CatalogModel? Find(string instance, string model) =>
        Instance(instance)?.Models.FirstOrDefault(m => m.Id == model) ?? selected.GetValueOrDefault((instance, model));

    /// Only a confirmed selection outside the short list needs its option descriptors after the search closes.
    public void Remember(Entry entry)
    {
        if (entry.Provider is { Selectable: true, Omitted: > 0 } p && ReferenceEquals(Instance(p.Instance), p)
            && !p.Models.Any(m => m.Id == entry.Model.Id)) selected[(p.Instance, entry.Model.Id)] = entry.Model;
    }

    /// The reasoning-level option of a model (the first of EffortIds it takes, with levels to pick); null when it takes none.
    public static T3Option? EffortOf(T3CatalogModel model) => model.Options.FirstOrDefault(o => Array.IndexOf(EffortIds, o.Id) >= 0 && o.Values.Count > 0);

    /// Only the star tab spans accounts. A server search may match an alias or a sub-provider that isn't in
    /// the short label. Prefer its order, then any remaining local matches beyond the server's result limit.
    public IEnumerable<Entry> Entries(string? instance, string query, T3Catalog? results = null)
    {
        foreach (var provider in providers)
        {
            if (instance is not null && provider.Instance != instance || !provider.Selectable) continue;
            IEnumerable<T3CatalogModel> models = provider.Models;
            if (instance is null) models = models.Where(m => m.Favorite);
            if (query.Length > 0)
            {
                bool Match(string value) => value.Contains(query, StringComparison.OrdinalIgnoreCase);
                models = models.Where(m => Match(m.Name) || Match(AiModels.T3DisplayId(m.Id)) || Match(provider.Name));
                if (instance is not null && provider.Omitted > 0 && results?.Instance(instance) is { Selectable: true } found)
                    models = found.Models.Concat(models);
            }
            foreach (var model in models.DistinctBy(m => m.Id)) yield return new Entry(provider, model);
        }
    }
}
