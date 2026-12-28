using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.Ocr;

/// One menu for how to translate, the AI model and its thinking level. The model lists are
/// those of Settings. A live reading keeps its two methods and doesn't change AI settings.
internal sealed partial class TranslateWindow
{
    private readonly PickerMenu models = new(264, hideFromCapture: true);
    private PickChip? modelChip;

    private PickChip ModelChip()
    {
        string name = UseLens || live ? WayName(UseLens) : AiModels.Who(Translator.Model(Translator.Provider()));
        var chip = modelChip = PickChip.Choice(name, () =>
        {
            Activate();
            if (modelChip is not { } anchor) return;
            anchor.Held = true;
            models.Open(Choices(), anchor, above: !live);
        });
        chip.Margin = new System.Windows.Thickness(ActionButton.Gap, 0, 0, 0);
        return chip;
    }

    private List<PickerItem> Choices()
    {
        var items = new List<PickerItem>();
        if (!area.IsEmpty)
        {
            items.Add(new(WayName(false), Checked: !UseLens, Run: () => { if (UseLens) ToggleWay(); }));
            items.Add(new(WayName(true), Checked: UseLens, Run: () => { if (!UseLens) ToggleWay(); }));
            if (UseLens || live) return items;
        }
        var settings = Settings.Current;
        string provider = Translator.Provider();
        items.Add(PickerItem.Section(Tr("번역 엔진", "Translation Engine")));
        foreach (var side in Translator.Providers())
        {
            bool current = side == provider;
            items.Add(new(side == "api" ? "API" : Translator.Label(side), Checked: current, Run: () =>
            {
                if (current) return;
                settings.TranslateProvider = side;
                Changed();
            }));
        }
        string model = Translator.Model(provider);
        var levels = Translator.Levels(provider);
        if (levels.Length > 0)
        {
            items.Add(PickerItem.Section(Tr("생각 수준", "Thinking level")));
            string? effort = Translator.Effort(provider);
            foreach (string level in levels)
                items.Add(new(AiModels.EffortName(level), Checked: level == effort, Run: () =>
                {
                    if (level == effort) return;
                    Translator.SetEffort(provider, level);
                    Chrome();
                    Again();
                }));
        }
        switch (provider)
        {
            case "claude":
                var options = AiModels.Claude();
                if (!options.Contains(model)) options.Insert(0, model);
                Models(options.Select(m => (m, AiModels.Name(m))), model, m => settings.TranslateClaudeModel = m);
                break;
            case "chatgpt" when GptCatalog.All.Count > 0:
                Models(GptCatalog.All.Select(m => (m.Slug, m.Name)), AiModels.GptSlug(model), m => settings.TranslateGptModel = m);
                break;
            case "api":
                Models(ApiCatalog.Ids().Select(m => (m, AiModels.Who(m))), model, m => settings.TranslateApiModel = m);
                break;
            case "omp":
                var slugs = OmpModelList.Slugs().Prepend("").Append(settings.OmpFastModel).Distinct();
                Models(slugs.Select(m => (m, m.Length == 0 ? OmpCli.ShortName(m) : OmpModelList.NameOf(m))), settings.OmpFastModel, m => settings.OmpFastModel = m);
                break;
        }
        return items;

        void Models(IEnumerable<(string id, string label)> options, string? current, Action<string> pick)
        {
            items.Add(PickerItem.Section(Tr("모델", "Model")));
            foreach (var (id, label) in options)
                items.Add(new(label, Checked: current == id, Run: () =>
                {
                    if (id == current) return;
                    pick(id);
                    Changed();
                }));
        }

        void Changed()
        {
            Settings.Save();
            Chrome();
            Again();
        }
    }
}
