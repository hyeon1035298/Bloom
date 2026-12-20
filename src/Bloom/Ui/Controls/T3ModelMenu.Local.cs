using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using Bloom.Ai;
using Entry = Bloom.Ai.T3Catalog.Entry;

namespace Bloom.Ui;

/// The same view can browse Bloom's own lists. These rows never enter the server catalog or use T3's
/// model identifiers. Only the owner of the conversation may commit a local choice.
internal sealed partial class T3ModelMenu
{
    internal Action<string, string?, LocalFastMode?>? ApplyLocal { get; init; }
    private bool Local => ApplyLocal is not null;
    private T3Catalog? localCatalog;
    private string? localLevel;
    private LocalFastMode? initialFast, localFast;
    private T3Catalog MenuCatalog => Local ? localCatalog ??= LocalCatalog() : chats.Catalog!;
    private string IdOf(Entry row) => Local ? row.Model.Id : row.Id;

    private T3Catalog LocalCatalog()
    {
        // A normal window is tied to its account. Quick AI already allows an explicit provider change.
        var ids = quick ? AiModels.All() : ChatSides.Models(ChatSides.KeyOf(thread));
        if (!ids.Contains(initial)) ids.Insert(0, initial);
        var providers = new List<T3Provider>();
        foreach (var group in ids.Where(m => !AiModels.IsT3(m)).Distinct().GroupBy(LocalSide))
        {
            string kind = AiModels.Provider(group.First());
            string driver = kind switch { "chatgpt" => "codex", "claude" => "claudeAgent", _ => kind };
            string title = AiModels.ApiProviderOf(group.First())?.Name ?? ChatSides.KindName(kind);
            var models = group.Select(m => new T3CatalogModel(m, AiModels.Name(m), [])).ToList();
            providers.Add(new T3Provider(group.Key, driver, title, true, models));
        }
        return new T3Catalog(providers);
    }

    private static string LocalSide(string model) =>
        AiModels.ApiParts(model) is { } api ? "api:" + api.provider : AiModels.Provider(model);

    internal void RefreshLocal()
    {
        if (!Local || !IsOpen || !current()) return;
        localCatalog = null;
        if (instance is null || MenuCatalog.Instance(instance) is null) instance = LocalSide(initial);
        Filter();
    }

    private string PreviewLevel(string model)
    {
        if (model == chosen && localLevel is not null) return localLevel;
        if (model == initial) return Chats.EffortOf(thread);
        if (thread.Effort is not null && AiModels.Provider(initial) == AiModels.Provider(model) &&
            !(AiModels.OmpSlug(model) is { } slug && OmpModelList.EffortOf(slug) is not null))
            return AiModels.Fit(model, thread.Effort);
        return AiModels.DefaultEffort(model);
    }

    // Use the same effort names as T3, except the local "fast" value means thinking off.
    internal static string LevelName(string value) =>
        value is "fast" or "off" or "none" or AiModels.Auto ? AiModels.EffortName(value) : OptionName(value);

    internal static string SpeedLabel(ChatThread? owner) => LocalFastMode.Current(owner) is null ? "" : " · Fast";

    private bool PaintLocalOptions(Entry entry)
    {
        string model = IdOf(entry);
        if (thread.Id.Length > 0 && LocalFastMode.Available(model) is { } target &&
            (quick || ChatSides.KeyOf(thread) == AiModels.Provider(model) + ":" + target.Account))
        {
            bool on = target == localFast;
            Toggle(AiModels.IsChatGpt(model) ? foot : extra, OptionName("fastMode"), on, () =>
            {
                Select(entry);
                localFast = on ? null : target;
                Paint();
                Keyboard.Focus(search);
            });
        }
        if (!AiModels.HasEffort(model)) return false;
        caption.Text = Tr("생각 수준", "Thinking level");
        string level = PreviewLevel(model);
        string? recommended = AiModels.GptSlug(model) is { } slug ? GptCatalog.Find(slug)?.DefaultLevel : null;
        foreach (string value in AiModels.Efforts(model).OrderBy(v => v == "fast"))
        {
            AddChoice(LevelName(value), value == level, value == recommended, () =>
            {
                Select(entry);
                localLevel = value;
                Paint();
                Keyboard.Focus(search);
            });
        }
        return true;
    }

    private void FinishLocal()
    {
        if (!canceled && Dirty && AiModels.Normalize(thread.Model) == initial &&
            thread.T3 is null && !AiModels.IsT3(chosen))
        {
            // Lists may have changed while the popup was open. Never silently substitute another model or level.
            if (chosen != initial && LocalCatalog().Instance(LocalSide(chosen))?.Models.Any(m => m.Id == chosen) != true) return;
            if (localLevel is not null && (!AiModels.HasEffort(chosen) || !AiModels.Efforts(chosen).Contains(localLevel))) return;
            if (initialFast != LocalFastMode.Current(thread) || localFast is not null && localFast != LocalFastMode.Available(chosen)) return;
            ApplyLocal!(chosen, localLevel, localFast);
            refresh();
        }
        if (restoreFocus) focus();
    }
}
