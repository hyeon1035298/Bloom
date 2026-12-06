using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.Ai;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// The model chip and the thinking-level chip of a session's AI (LabAiChoice): a click opens the list under the chip and a
/// pick replaces the choice. The level chip goes when the model takes no level.
internal sealed class ImagePromptAiChips : StackPanel
{
    private const double ChipHeight = 28, MenuWidth = 264;

    private readonly PickerMenu picker = new(MenuWidth);
    private readonly Func<LabAiChoice> get;
    private readonly Action<LabAiChoice> set;

    public ImagePromptAiChips(Func<LabAiChoice> get, Action<LabAiChoice> set)
    {
        this.get = get;
        this.set = set;
        Orientation = Orientation.Horizontal;
        Paint();
    }

    private void Paint()
    {
        Children.Clear();
        var ai = get();
        string model = AiModels.Normalize(ai.Model);
        Children.Add(Chip(AiModels.Name(model), ProviderLogo(model), OpenModels));
        if (!AiModels.HasEffort(model)) return;
        var level = Chip(Tr("생각 ", "Thinking ") + AiModels.EffortName(ai.Effort ?? LabAiChoice.Level), null, OpenLevels);
        level.Margin = new Thickness(8, 0, 0, 0);
        Children.Add(level);
    }

    private void OpenModels(FrameworkElement chip)
    {
        string current = AiModels.Normalize(get().Model);
        var items = new List<PickerItem>();
        foreach (var group in AiModels.All().GroupBy(AiModels.Provider))
        {
            items.Add(PickerItem.Section(SideName(group.Key)));
            items.AddRange(group.Select(m => new PickerItem(AiModels.Name(m), Checked: m == current, Run: () => Pick(m))));
        }
        picker.Open(items, chip, above: false);
    }

    private void OpenLevels(FrameworkElement chip)
    {
        var ai = get();
        string now = ai.Effort ?? LabAiChoice.Level;
        var items = AiModels.Efforts(ai.Model).Select(e => new PickerItem(AiModels.EffortName(e), Checked: e == now, Run: () =>
        {
            set(ai with { Effort = e });
            Paint();
        })).ToList();
        picker.Open(items, chip, above: false);
    }

    private void Pick(string model)
    {
        var ai = get();
        set(new LabAiChoice(AiModels.Provider(model), model, AiModels.Fit(model, ai.Effort ?? LabAiChoice.Level)));
        Paint();
    }

    private static string SideName(string provider) => provider switch
    {
        "claude" => "Claude",
        "chatgpt" => "ChatGPT",
        "omp" => "omp",
        _ => "API",
    };

    private static string? ProviderLogo(string model) => AiModels.Provider(model) switch
    {
        "claude" => OfficialLogos.For("claude"),
        "chatgpt" => OfficialLogos.For("chatgpt"),
        _ => null,
    };

    /// A pill with the control fill: the company's mark when there is one, the words and ▾.
    private static SmoothBorder Chip(string label, string? logo, Action<FrameworkElement> open)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (UsageLogo.Of(logo, 13) is { } mark)
        {
            mark.VerticalAlignment = VerticalAlignment.Center;
            mark.Margin = new Thickness(0, 0, 7, 0);
            row.Children.Add(mark);
        }
        row.Children.Add(Theme.T(label, 12, Theme.P.Text, Theme.Regular, false));
        var chevron = Theme.Glyph(G.Down, 9, Theme.P.TextFaint);
        chevron.Margin = new Thickness(7, 1, 0, 0);
        row.Children.Add(chevron);
        var b = ButtonLook.Apply(new SmoothBorder
        {
            Height = ChipHeight,
            Role = () => Radii.Control(8, ChipHeight),
            Padding = new Thickness(12, 0, 12, 0),
            Child = row,
            Cursor = Cursors.Hand,
        });
        b.MouseLeftButtonUp += (_, e) =>
        {
            open(b);
            e.Handled = true;
        };
        return b;
    }
}
