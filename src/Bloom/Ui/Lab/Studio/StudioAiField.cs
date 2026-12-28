using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using Bloom.Ai;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// The AI a job asks, on one field of a start's right column: the company's mark, the model and its thinking level. Its
/// list has every side's models (the side follows the pick) and the levels; a pick changes the session's Ai in place.
internal sealed class StudioAiField : StudioButton
{
    private readonly LabSession session;

    public StudioAiField(LabSession session, ILabHost host)
    {
        this.session = session;
        Height = StudioField.Tall;
        Role = () => Radii.Field;
        Padding = new Thickness(10, 0, 10, 0);
        ButtonLook.Quiet(this);
        StudioLook.Pressed(this, () => host.Picker.Open(LabAiMenu.ModelsAndLevels(session.Ai, true, ai =>
        {
            session.Ai = ai;
            Paint();
        }), this, above: false));
        Paint();
    }

    private void Paint()
    {
        string id = AiModels.Normalize(session.Ai.Model);
        var row = new DockPanel();
        if (UsageLogo.Of(ChatWindow.ProviderLogo(id), 14) is { } logo)
        {
            logo.VerticalAlignment = VerticalAlignment.Center;
            logo.Margin = new Thickness(0, 0, 9, 0);
            row.Children.Add(logo);
        }
        var down = Theme.Glyph(G.Down, 8, Theme.P.TextFaint);
        down.Margin = new Thickness(9, 1, 0, 0);
        DockPanel.SetDock(down, Dock.Right);
        row.Children.Add(down);
        if (AiModels.HasEffort(id) && AiModels.LevelBeside(LabAiMenu.Level(session.Ai)) is { } said)
        {
            var level = Theme.Label(said, 13, Theme.P.TextDim, inBorder: true);
            DockPanel.SetDock(level, Dock.Right);
            row.Children.Add(level);
        }
        row.Children.Add(Theme.Label(AiModels.Name(id), 13, Theme.P.Text, Theme.Medium, ellipsis: true, inBorder: true));
        AutomationProperties.SetName(this, AiModels.WithLevel(AiModels.Name(id), AiModels.HasEffort(id) ? LabAiMenu.Level(session.Ai) : null));
        Child = row;
    }
}
