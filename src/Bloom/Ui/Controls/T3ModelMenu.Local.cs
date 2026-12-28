using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Ai;
using Bloom.Core;
using Entry = Bloom.Ai.T3Catalog.Entry;

namespace Bloom.Ui;

/// The same view can browse Bloom's own lists. These rows never enter the server catalog or use T3's
/// model identifiers. Only the owner of the conversation may commit a local choice.
internal sealed partial class T3ModelMenu
{
    internal Action<string, string?, LocalFastMode?>? ApplyLocal { get; init; }

    /// Opens the page an AI tool that is not on this PC is installed on: a last row under the AIs. Null: all are here.
    internal Action? AddTools { get; init; }
    private bool Local => ApplyLocal is not null;
    private T3Catalog? localCatalog;
    private string? localLevel;
    private LocalFastMode? initialFast, localFast;
    private T3Catalog MenuCatalog => Local ? localCatalog ??= LocalCatalog() : chats.Catalog!;
    private string IdOf(Entry row) => Local ? row.Model.Id : row.Id;

    /// Starts from what the conversation has now.
    private void TakeOwn()
    {
        initial = chosen = AiModels.Normalize(thread.Model);
        initialFast = localFast = LocalFastMode.Current(thread);
    }

    /// Every AI Bloom can chat with, each with its models. A conversation goes on with another AI's model as it is told
    /// what was said so far (Chats).
    private T3Catalog LocalCatalog()
    {
        var ids = AiModels.All().ToList();
        if (!ids.Contains(initial)) ids.Insert(0, initial);
        var providers = new List<T3Provider>();
        foreach (var group in ids.Where(m => !AiModels.IsT3(m)).Distinct().GroupBy(LocalSide))
        {
            string kind = AiModels.Provider(group.First());
            string driver = kind switch { "chatgpt" => "codex", "claude" => "claudeAgent", _ => kind };
            string title = AiModels.ApiProviderOf(group.First())?.Name ?? ChatSides.KindName(kind);
            var listed = kind is "claude" or "chatgpt" ? OwnModels(kind) : group;
            providers.Add(new T3Provider(group.Key, driver, title, true, listed.Select(m => new T3CatalogModel(m, AiModels.Name(m, On(m)), [])).ToList()));
        }
        return new T3Catalog(providers);
    }

    /// The conversation stays in its account, which may list other models than the one new chats use.
    private IEnumerable<string> OwnModels(string kind)
    {
        var models = ChatSides.Models(kind + ":" + ChatSides.AccountOf(thread, kind).Id);
        return AiModels.Provider(initial) != kind || models.Contains(initial) ? models : models.Prepend(initial);
    }

    /// The account the conversation runs `model` on.
    private AiAccount On(string model) => ChatSides.AccountFor(thread, model);

    private static string LocalSide(string model) =>
        AiModels.ApiParts(model) is { } api ? "api:" + api.provider : AiModels.Provider(model);

    internal void RefreshLocal()
    {
        if (!Local || !IsOpen || !current()) return;
        localCatalog = null;
        if (instance is null || MenuCatalog.Instance(instance) is null) instance = LocalSide(initial);
        PaintSources();
        Filter();
    }

    private string PreviewLevel(string model)
    {
        if (model == chosen && localLevel is not null) return localLevel;
        if (model == initial) return Chats.EffortOf(thread);
        if (thread.Effort is not null && AiModels.Provider(initial) == AiModels.Provider(model) &&
            !(AiModels.OmpSlug(model) is { } slug && OmpModelList.EffortOf(slug) is not null))
            return AiModels.Fit(model, thread.Effort, On(model));
        return AiModels.DefaultEffort(model, On(model));
    }

    // Use the same effort names as T3, except the local "fast" value means thinking off.
    internal static string LevelName(string value) =>
        value is "fast" or "off" or "none" or AiModels.Auto ? AiModels.EffortName(value) : OptionName(value);

    internal static string SpeedLabel(ChatThread? owner) => LocalFastMode.Current(owner) is null ? "" : ", Fast";

    private bool PaintLocalOptions(Entry entry)
    {
        string model = IdOf(entry);
        if (thread.Id.Length > 0 && LocalFastMode.Available(model, thread) is { } target)
        {
            bool on = target == localFast;
            Toggle(OptionName(FastOption), on, () =>
            {
                Select(entry);
                localFast = on ? null : target;
                PaintModels();
                search.Focus();
            });
        }
        var account = On(model);
        if (!AiModels.HasEffort(model, account)) return false;
        string? recommended = AiModels.GptSlug(model) is { } slug ? GptCatalog.Find(slug, account)?.DefaultLevel : null;
        Levels(AiModels.Efforts(model, account).OrderBy(v => v == "fast").ToList(), PreviewLevel(model), recommended, LevelName, value =>
        {
            Select(entry);
            localLevel = value;
            PaintModels();
            search.Focus();
        });
        return true;
    }

    private void FinishLocal()
    {
        if (!canceled && Dirty && AiModels.Normalize(thread.Model) == initial &&
            thread.T3 is null && !AiModels.IsT3(chosen))
        {
            // Lists may have changed while the popup was open. Never silently substitute another model or level.
            if (chosen != initial && LocalCatalog().Instance(LocalSide(chosen))?.Models.Any(m => m.Id == chosen) != true) return;
            if (localLevel is not null && (!AiModels.HasEffort(chosen, On(chosen)) || !AiModels.Efforts(chosen, On(chosen)).Contains(localLevel))) return;
            if (initialFast != LocalFastMode.Current(thread) || localFast is not null && localFast != LocalFastMode.Available(chosen, thread)) return;
            ApplyLocal!(chosen, localLevel, localFast);
            refresh();
        }
        if (restoreFocus) focus();
    }
}
