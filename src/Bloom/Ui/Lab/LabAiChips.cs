using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.Ai;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// The AI a lab session asks, as two chips on a screen's start panel: the model (every side's, the side follows the
/// pick) and the thinking level (for a model that has levels). A pick changes the session's Ai in place; the screen
/// saves the session when the experiment starts. After the start the composer under the result has the same choice.
internal sealed class LabAiChips : StackPanel
{
    private const double ChipHeight = 30, MenuWidth = 264, ChipGap = 8;

    private readonly LabSession session;
    private readonly PickerMenu picker = new(MenuWidth);

    public LabAiChips(LabSession session)
    {
        this.session = session;
        Orientation = Orientation.Horizontal;
        VerticalAlignment = VerticalAlignment.Center;
        Paint();
    }

    private void Paint()
    {
        Children.Clear();
        string model = AiModels.Normalize(session.Ai.Model);
        Children.Add(Chip(AiModels.Name(model), ChatWindow.ProviderLogo(model), b => picker.Open(LabAiMenu.Models(session.Ai, true, Pick), b, above: false)));
        if (!AiModels.HasEffort(model)) return;
        var level = Chip(LabAiMenu.LevelLabel(session.Ai), null, b => picker.Open(LabAiMenu.Levels(session.Ai, Pick), b, above: false));
        level.Margin = new Thickness(ChipGap, 0, 0, 0);
        Children.Add(level);
    }

    private void Pick(LabAiChoice ai)
    {
        session.Ai = ai;
        Paint();
    }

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
