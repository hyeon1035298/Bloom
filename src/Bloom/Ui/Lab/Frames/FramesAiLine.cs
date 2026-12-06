using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Lab;

namespace Bloom.Ui;

/// The line over the preview that says what the AI chose as the first draft (device, orientation, background, padding) and
/// why, with 첫 안으로 되돌리기. With no draft (the AI could not be asked, or failed) it says so and offers to ask again.
internal sealed class FramesAiLine : Grid
{
    private const double SparkleSize = 13;

    private readonly TextBlock summary = Theme.T("", 13, Theme.P.Text, Theme.Medium, true);
    private readonly TextBlock reason = Theme.T("", 12, Theme.P.TextFaint, Theme.Regular, true);
    private readonly TextBlock action = Theme.T("", 12, Theme.P.TextDim, Theme.Medium, false);
    private readonly SmoothBorder actionKey;
    private Action? run;

    public FramesAiLine()
    {
        Height = 36;
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var head = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
        var mark = Theme.Sparkle(SparkleSize, Theme.P.Accent);
        mark.Margin = new Thickness(0, 0, 8, 0);
        head.Children.Add(mark);
        head.Children.Add(Theme.T(Tr("AI 첫 안", "AI first draft"), 12.5, Theme.P.TextDim, Theme.Regular, false));
        Children.Add(head);

        summary.Margin = new Thickness(0, 0, 14, 0);
        summary.VerticalAlignment = VerticalAlignment.Center;
        SetColumn(summary, 1);
        Children.Add(summary);

        reason.VerticalAlignment = VerticalAlignment.Center;
        SetColumn(reason, 2);
        Children.Add(reason);

        actionKey = new SmoothBorder
        {
            Height = 28,
            Role = () => Radii.Control(8, 28),
            Padding = new Thickness(11, 0, 11, 0),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            Child = action,
            VerticalAlignment = VerticalAlignment.Center,
        };
        actionKey.MouseEnter += (_, _) => actionKey.Background = Theme.P.Hover;
        actionKey.MouseLeave += (_, _) => actionKey.Background = Brushes.Transparent;
        actionKey.MouseLeftButtonUp += (_, e) =>
        {
            run?.Invoke();
            e.Handled = true;
        };
        SetColumn(actionKey, 3);
        Children.Add(actionKey);
    }

    /// The first draft: what it is and why; the key puts the controls back to it.
    public void ShowDraft(FramesSettings draft, string? why, Action revert)
    {
        summary.Text = draft.Describe();
        reason.Text = why ?? "";
        reason.ToolTip = why;
        action.Text = Tr("첫 안으로 되돌리기", "Back to the first draft");
        run = revert;
        actionKey.Visibility = Visibility.Visible;
    }

    /// No draft: `why` (the error, when there is one) and a key to ask again.
    public void ShowMissing(string? why, Action again)
    {
        summary.Text = Tr("첫 안을 받지 못했습니다", "No first draft");
        reason.Text = why ?? "";
        reason.ToolTip = why;
        action.Text = Tr("다시 받기", "Ask again");
        run = again;
        actionKey.Visibility = Visibility.Visible;
    }
}
