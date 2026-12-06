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

/// The AI a lab session asks, as two chips on the start panel: the model (from its side's list) and the thinking level
/// (for a model that has levels). A pick changes the session's Ai in place; the caller saves it when the experiment starts.
internal sealed class FramesAiChips : StackPanel
{
    private const double MenuWidth = 264, ChipHeight = 30;

    private readonly LabSession session;
    private readonly PickerMenu picker = new(MenuWidth);

    public FramesAiChips(LabSession session)
    {
        this.session = session;
        Orientation = Orientation.Horizontal;
        Paint();
    }

    private void Paint()
    {
        Children.Clear();
        var ai = session.Ai;
        var model = Chip(AiModels.Name(ai.Model), ProviderLogo(ai.Provider), OpenModels);
        Children.Add(model);
        if (!AiModels.HasEffort(ai.Model)) return;
        var effort = Chip(Tr($"생각 {AiModels.EffortName(ai.Effort ?? AiModels.Auto)}", $"Thinking {AiModels.EffortName(ai.Effort ?? AiModels.Auto)}"), null, OpenEfforts);
        effort.Margin = new Thickness(8, 0, 0, 0);
        Children.Add(effort);
    }

    private void OpenModels(FrameworkElement anchor)
    {
        var ai = session.Ai;
        var ids = AiModels.All().Where(m => AiModels.Provider(m) == ai.Provider).ToList();
        if (!ids.Contains(ai.Model)) ids.Insert(0, ai.Model);
        var items = ids.Select(m => new PickerItem(AiModels.Name(m), Checked: m == ai.Model, Run: () =>
        {
            session.Ai = ai with { Model = m, Effort = AiModels.Fit(m, ai.Effort ?? LabAiChoice.Level) };
            Paint();
        })).ToList();
        picker.Open(items, anchor, above: false);
    }

    private void OpenEfforts(FrameworkElement anchor)
    {
        var ai = session.Ai;
        var items = AiModels.Efforts(ai.Model).Select(e => new PickerItem(AiModels.EffortName(e), Checked: e == ai.Effort, Run: () =>
        {
            session.Ai = ai with { Effort = e };
            Paint();
        })).ToList();
        picker.Open(items, anchor, above: false);
    }

    private static string? ProviderLogo(string provider) => provider is "claude" or "chatgpt" ? OfficialLogos.For(provider) : null;

    /// A capsule with an optional logo, the words and a small ▾; a click opens `open` over it.
    private static SmoothBorder Chip(string label, string? logo, Action<FrameworkElement> open)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (UsageLogo.Of(logo, 13) is { } mark)
        {
            mark.Margin = new Thickness(0, 0, 7, 0);
            mark.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(mark);
        }
        line.Children.Add(Theme.T(label, 12, Theme.P.Text, Theme.Regular, false));
        var chevron = Theme.Glyph(G.Down, 9, Theme.P.TextFaint);
        chevron.Margin = new Thickness(7, 1, 0, 0);
        line.Children.Add(chevron);
        var chip = new SmoothBorder
        {
            Height = ChipHeight,
            Role = () => Radii.Control(8, ChipHeight),
            Padding = new Thickness(12, 0, 12, 0),
            Cursor = Cursors.Hand,
            Child = line,
        };
        ButtonLook.Apply(chip);
        chip.MouseLeftButtonUp += (_, e) =>
        {
            open(chip);
            e.Handled = true;
        };
        return chip;
    }
}
