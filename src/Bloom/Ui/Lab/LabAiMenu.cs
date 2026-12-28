using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Lab;

namespace Bloom.Ui;

/// The lists a lab session's AI is picked from, for the AI line of the right column (StudioAiField) and the ask line's
/// chip: the models and the thinking levels. A pick hands the new LabAiChoice back; the caller keeps it.
internal static class LabAiMenu
{
    /// The level the session asks at: its own, else the lab's default level as near as the model takes it.
    public static string Level(LabAiChoice ai) => ai.Effort ?? AiModels.Fit(ai.Model, LabAiChoice.Level);

    /// `ai` on `model`: the side follows the model, the level stays as near as the model takes it.
    public static LabAiChoice With(LabAiChoice ai, string model) =>
        new(AiModels.Provider(model), model, AiModels.HasEffort(model) ? AiModels.Fit(model, Level(ai)) : null);

    /// Every side's models under its name (before the start, when the side can still change), or only the session's
    /// side's as the chat composer lists them (its account's own, an API provider's own).
    public static List<PickerItem> Models(LabAiChoice ai, bool everySide, Action<LabAiChoice> pick)
    {
        string current = AiModels.Normalize(ai.Model);
        PickerItem Item(string m) => new(AiModels.Name(m), Checked: m == current, Run: () => pick(With(ai, m)));
        if (!everySide) return SideModels(ai).Select(Item).ToList();
        var items = new List<PickerItem>();
        foreach (var group in AiModels.All().GroupBy(AiModels.Provider))
        {
            items.Add(PickerItem.Section(ChatSides.KindName(group.Key)));
            items.AddRange(group.Select(Item));
        }
        return items;
    }

    /// One list for both: the model's levels, then the models (Models).
    public static List<PickerItem> ModelsAndLevels(LabAiChoice ai, bool everySide, Action<LabAiChoice> pick)
    {
        var items = new List<PickerItem>();
        if (AiModels.HasEffort(AiModels.Normalize(ai.Model)))
        {
            items.Add(PickerItem.Section(Tr("생각 수준", "Thinking level")));
            items.AddRange(Levels(ai, pick));
        }
        if (!everySide) items.Add(PickerItem.Section(Tr("모델", "Model")));
        items.AddRange(Models(ai, everySide, pick));
        return items;
    }

    /// The model's levels, the one asked at checked.
    public static List<PickerItem> Levels(LabAiChoice ai, Action<LabAiChoice> pick)
    {
        string now = Level(ai);
        return AiModels.Efforts(ai.Model).Select(e => new PickerItem(AiModels.EffortName(e), Checked: e == now, Run: () => pick(ai with { Effort = e }))).ToList();
    }

    /// The models of the session's side, its own model first when the list lacks it.
    private static List<string> SideModels(LabAiChoice ai)
    {
        string key = ai.Provider switch
        {
            "claude" or "chatgpt" => ai.Provider + ":" + AiAccounts.Chat(ai.Provider).Id,
            "api" => "api:" + (AiModels.ApiParts(ai.Model)?.provider ?? ""),
            _ => ai.Provider,
        };
        var ids = ChatSides.Models(key);
        if (!ids.Contains(ai.Model)) ids.Insert(0, ai.Model);
        return ids;
    }
}
