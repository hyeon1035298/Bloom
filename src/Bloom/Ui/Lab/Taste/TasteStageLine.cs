using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// 측정 → 쓰기 → 검사 → 고치기: a tick for each stage done, a pulsing ring on the one running, a red or amber mark on the one a
/// run failed or was stopped at, and beside 고치기 the round and what the check said.
internal sealed class TasteStageLine : SmoothBorder
{
    private const double Ring = 18, PulseSeconds = 0.9, ConnectorOpacity = 0.55;

    public TasteStageLine()
    {
        Background = Theme.P.Card;
        BorderBrush = Theme.P.CardLine;
        BorderThickness = new Thickness(1);
        Role = () => Radii.Card(10);
        Height = 38;
        Padding = new Thickness(14, 0, 14, 0);
        Show(TasteProgress.Start, false);
    }

    /// Draws `progress`; `stopped`: a stage that did not finish was stopped by the user, not failed.
    public void Show(TasteProgress progress, bool stopped)
    {
        var row = new Grid { VerticalAlignment = VerticalAlignment.Center };
        var stages = Enum.GetValues<TasteStage>();
        for (int i = 0; i < stages.Length; i++)
        {
            var stage = stages[i];
            if (i > 0)
            {
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 16 });
                var line = new Border
                {
                    Height = 1,
                    Margin = new Thickness(10, 0, 10, 0),
                    Background = progress.StateOf(stage) != TasteStepState.Pending ? Theme.P.Accent : Theme.P.Line,
                    Opacity = progress.StateOf(stage) != TasteStepState.Pending ? ConnectorOpacity : 1,
                };
                Grid.SetColumn(line, row.ColumnDefinitions.Count - 1);
                row.Children.Add(line);
            }
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var step = Step(stage, progress, stopped);
            Grid.SetColumn(step, row.ColumnDefinitions.Count - 1);
            row.Children.Add(step);
        }
        Child = row;
    }

    private static FrameworkElement Step(TasteStage stage, TasteProgress progress, bool stopped)
    {
        var state = progress.StateOf(stage);
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(Mark(state, stopped));
        bool on = state != TasteStepState.Pending;
        var label = Theme.T(Label(stage), 12.5, on ? Theme.P.Text : Theme.P.TextFaint, Theme.Regular, false);
        label.Margin = new Thickness(7, 0, 0, 0);
        row.Children.Add(label);
        if (progress.Note(stage) is { } note)
        {
            var text = Theme.T(note, 11.5, Theme.P.TextDim, Theme.Regular, false);
            text.Margin = new Thickness(8, 0, 0, 0);
            row.Children.Add(text);
        }
        return row;
    }

    private static string Label(TasteStage stage) => stage switch
    {
        TasteStage.Measure => Tr("측정", "Measure"),
        TasteStage.Write => Tr("쓰기", "Write"),
        TasteStage.Check => Tr("검사", "Check"),
        _ => Tr("고치기", "Fix"),
    };

    private static FrameworkElement Mark(TasteStepState state, bool stopped)
    {
        var holder = new Grid { Width = Ring, Height = Ring };
        switch (state)
        {
            case TasteStepState.Done:
                holder.Children.Add(new Ellipse { Fill = Theme.P.Accent });
                holder.Children.Add(Theme.Glyph(G.Check, 9, Theme.P.AccentInk));
                break;
            case TasteStepState.Running:
                var ring = new Ellipse { Stroke = Theme.P.Accent, StrokeThickness = 1.5, Margin = new Thickness(0.75) };
                var dot = new Ellipse { Fill = Theme.P.Accent, Width = 6, Height = 6 };
                holder.Children.Add(ring);
                holder.Children.Add(dot);
                holder.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0.45, TimeSpan.FromSeconds(PulseSeconds)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
                break;
            case TasteStepState.Failed:
                var fill = stopped ? Theme.P.Warn : Theme.P.DangerFill;
                holder.Children.Add(new Ellipse { Fill = fill });
                holder.Children.Add(Theme.Glyph(stopped ? G.Stop : G.Close, 8, Theme.P.DangerInk));
                break;
            default:
                holder.Children.Add(new Ellipse { Stroke = Theme.P.EdgeStrong, StrokeThickness = 1.5, Margin = new Thickness(0.75) });
                break;
        }
        return holder;
    }
}
