using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Bloom.Ai;
using Entry = Bloom.Ai.T3Catalog.Entry;

namespace Bloom.Ui;

/// The thinking levels of the model the plane is on, and its switches in the foot.
internal sealed partial class T3ModelMenu
{
    /// T3's option ids: a tier that speeds an answer up, Claude Code's own mode, and Claude's faster answers.
    private const string TierOption = "serviceTier", UltracodeOption = "ultracode", FastOption = "fastMode";

    private void PaintOptions()
    {
        toggles.Children.Clear();
        options.Children.Clear();
        levelsHead.Text = "";
        if (loading || shown.Count == 0) return;
        var entry = shown[index];
        bool levels = Local ? PaintLocalOptions(entry) : PaintT3Options(entry);
        levelsHead.Text = Tr("생각 수준", "Thinking level");
        if (!levels) options.Children.Insert(0, Said(Tr("이 모델은 생각 수준을 지원하지 않습니다.", "This model does not support thinking levels.")));
    }

    /// Whether the model has levels to choose from.
    private bool PaintT3Options(Entry entry)
    {
        var held = chats.OptionsFor(thread, entry.Id);
        string? Current(T3Option option) =>
            (chosen == entry.Id ? T3Wire.OptionValue(changes, option.Id) : null) ?? T3Wire.OptionValue(held, option.Id) ?? option.Default;
        var effort = T3Catalog.EffortOf(entry.Model);
        if (effort is not null) Levels(effort.Values, Current(effort), effort.Default, OptionName, value => Change(entry, effort, value));
        foreach (var option in entry.Model.Options)
        {
            if (option == effort || option.Values.Count == 0) continue;
            string? value = Current(option);
            if (option.Id == TierOption && option.Values.Contains("priority") && option.Values.Contains("default"))
            {
                Toggle(OptionName(FastOption), value == "priority", () => Change(entry, option, value == "priority" ? "default" : "priority"));
                if (option.Values.Contains("ultrafast"))
                    Toggle("Ultrafast", value == "ultrafast", () => Change(entry, option, value == "ultrafast" ? "default" : "ultrafast"));
                continue;
            }
            if (option.Boolean && option.Values.Count == 2)
            {
                bool on = value == "true";
                void Flip() => Change(entry, option, on ? "false" : "true");
                if (option.Id is UltracodeOption or FastOption) Toggle(OptionName(option.Id), on, Flip);
                else options.Children.Add(new PickerRow(null, OptionName(option.Id), Flip).End(new Switch(on) { IsHitTestVisible = false }));
                continue;
            }
            if (option.Values.Count == 1) continue; // nothing to choose: on the model's tooltip (About)
            options.Children.Add(Said(OptionName(option.Id)));
            foreach (string choice in option.Values)
                Choice(OptionName(choice), value == choice, option.Default == choice, null, () => Change(entry, option, choice));
        }
        return effort is not null;
    }

    /// The levels as rows, each with how deep it goes among them; one that turns thinking off or leaves it to the AI has
    /// no depth.
    private void Levels(IReadOnlyList<string> values, string? now, string? usual, Func<string, string> nameOf, Action<string> pick)
    {
        var deep = values.Where(IsDepth).ToList();
        foreach (string value in values)
            Choice(nameOf(value), value == now, value == usual, IsDepth(value) ? Depth(deep.IndexOf(value) + 1, deep.Count) : null, () => pick(value));
    }

    private static FrameworkElement Depth(int lit, int count) => new LevelBars(lit, count);

    private static bool IsDepth(string level) => level is not ("fast" or "off" or "none" or AiModels.Auto);

    /// How many rows a model's levels take.
    private int LevelCount(T3CatalogModel model) =>
        Local ? AiModels.HasEffort(model.Id, On(model.Id)) ? AiModels.Efforts(model.Id, On(model.Id)).Length : 0 : T3Catalog.EffortOf(model)?.Values.Count ?? 0;

    private void Choice(string name, bool on, bool usual, FrameworkElement? depth, Action run)
    {
        var row = new PickerRow(null, name, run);
        if (usual) row.End(PickerSpace.Note(Tr("기본", "Default")));
        row.End(depth);
        if (depth is LevelBars bars) row.Toned = bars.Choose;
        row.Chosen = on;
        options.Children.Add(row);
    }

    private void Toggle(string name, bool on, Action toggle) => toggles.Children.Add(new PickerToggle(name, on, toggle));

    internal static string OptionName(string value) => value switch
    {
        "xhigh" => "Extra High",
        FastOption => "Fast mode",
        "cyberAccessProgram" => "Cyber Access",
        TierOption => "Service Tier",
        _ => string.Join(" ", value.Split(['_', '-'], StringSplitOptions.RemoveEmptyEntries)
            .Select(word => char.ToUpperInvariant(word[0]) + word[1..])),
    };

    /// A model's name beside its AI's mark, which says the company already: "Claude Opus 5.5" → "Opus 5.5",
    /// "GPT-6.3-Astra" → "GPT-6.3 Astra".
    internal static string ShortName(string name)
    {
        const string claude = "Claude ", gpt = "GPT-";
        if (name.StartsWith(claude, StringComparison.Ordinal) && name.Length > claude.Length) return name[claude.Length..];
        return name.StartsWith(gpt, StringComparison.Ordinal) ? gpt + name[gpt.Length..].Replace('-', ' ') : name;
    }

    /// What the model chip of a conversation says: the model, and its thinking level (AiModels.LevelBeside) with Fast mode
    /// when it is on.
    internal static (string Name, string? Level) ChipWords(T3Chats t3, ChatThread? thread, string model) =>
        (ShortName(AiModels.IsT3(model) ? t3.ModelLabel(model) : AiModels.Name(model, ChatSides.AccountFor(thread, model))),
            WithFast(AiModels.LevelBeside(LevelOf(t3, thread, model), LevelName), thread, model));

    /// The same level under a title of its own, which names every one, off and the default too; null where there is none to
    /// say.
    internal static string? LevelTold(T3Chats t3, ChatThread? thread, string model) =>
        WithFast(LevelOf(t3, thread, model) is { } level ? LevelName(level) : null, thread, model);

    private static string? WithFast(string? level, ChatThread? thread, string model)
    {
        const string fast = "Fast";
        return AiModels.IsT3(model) || LocalFastMode.Current(thread) is null ? level : level is null ? fast : level + " " + fast;
    }

    /// The thinking level a conversation runs `model` at; null where there is none to pick.
    internal static string? LevelOf(T3Chats t3, ChatThread? thread, string model) =>
        AiModels.IsT3(model) ? t3.EffortsFor(model, thread)?.Current
        : !AiModels.HasEffort(model, ChatSides.AccountFor(thread, model)) ? null
        : thread is null ? AiModels.DefaultEffort(model) : Chats.EffortOf(thread);
}
