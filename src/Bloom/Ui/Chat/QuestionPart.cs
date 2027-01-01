using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.App;

namespace Bloom.Ui;

/// One question and its draft in a conversation or a notice. Only the choices and heading scroll on a tall notice:
/// the field, its next step and the way back stay in reach.
internal sealed class QuestionPart : StackPanel
{
    private readonly CardQuestion asked;
    private readonly List<OptionCard> options = new();
    private readonly TextBox box;
    private readonly Action changed;
    private bool typed;

    public QuestionPart(CardQuestion asked, FrameworkElement head, SmoothBorder? beside, Action changed, Action send, bool notice = false)
    {
        this.asked = asked;
        this.changed = changed;
        var top = new StackPanel { Children = { head } };
        if (asked.Header.Length > 0) head.ToolTip = asked.Header;
        if (asked.Multi)
        {
            var several = Theme.T(Tr("여러 개 선택", "Select multiple"), TextSize.Aside, Theme.P.TextDim);
            several.Margin = new Thickness(head is ChatStrip ? CardWords.Indent : 0, 2, 0, 0);
            top.Children.Add(several);
        }
        Panel cards = notice ? new StackPanel() : new CardRows(190, 12) { Most = 3 };
        cards.Margin = new Thickness(0, notice ? 12 : 16, 0, 0);
        for (int i = 0; i < asked.Choices.Count; i++)
        {
            int at = i;
            var card = new OptionCard(i + 1, asked.Choices[i], () => Pick(at));
            if (notice && i > 0) card.Margin = new Thickness(0, 6, 0, 0);
            options.Add(card);
            cards.Children.Add(card);
        }
        top.Children.Add(cards);
        if (notice)
        {
            cards.Cursor = Cursors.Arrow;
            cards.Background = Brushes.Transparent;
            cards.MouseLeftButtonUp += (_, e) => e.Handled = true;
            var scroll = ToolUi.Scroll(top);
            scroll.MaxHeight = 360;
            Children.Add(scroll);
        }
        else Children.Add(top);

        box = new TextBox
        {
            FontFamily = Theme.Sans,
            FontSize = 14,
            Foreground = Theme.P.Text,
            CaretBrush = Theme.P.Accent,
            SelectionBrush = Theme.P.Selection,
            SelectionOpacity = 1,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            Template = Launcher.BareTextBox(),
        };
        var hint = Theme.T(Tr("직접 쓰기", "Write your own"), 14, Theme.P.TextFaint);
        hint.IsHitTestVisible = false;
        AutomationProperties.SetName(box, hint.Text);
        AutomationProperties.SetHelpText(box, asked.Text);
        box.TextChanged += (_, _) =>
        {
            hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            typed = !string.IsNullOrWhiteSpace(box.Text);
            box.Foreground = Theme.P.Text;
            if (typed && !asked.Multi) options.ForEach(o => o.Chosen = false);
            changed();
        };
        box.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            if (!e.IsRepeat) send();
        };
        var well = new SmoothBorder
        {
            Background = Theme.P.Well,
            Role = () => Radii.Control(ActionButton.StepHeight),
            Height = ActionButton.StepHeight,
            Padding = new Thickness(14, 0, 14, 0),
            Cursor = Cursors.IBeam,
            Child = new Grid { Children = { hint, box } },
        };
        well.PreviewMouseLeftButtonDown += (_, _) =>
        {
            if (Window.GetWindow(this) is NoticeWindow w) w.Typing(true);
            box.Focus();
        };
        if (notice)
        {
            box.LostKeyboardFocus += (_, _) => EndTyping();
            box.Unloaded += (_, _) => EndTyping();
        }
        double gap = notice ? ActionButton.Gap : 12;
        var foot = new Grid { Margin = new Thickness(0, gap, 0, 0), Background = Brushes.Transparent, Children = { well } };
        if (notice) foot.MouseLeftButtonUp += (_, e) => e.Handled = true;
        if (beside is not null)
        {
            foot.ColumnDefinitions.Add(new ColumnDefinition());
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(beside, 1);
            beside.Margin = new Thickness(gap, 0, 0, 0);
            ((InvokeBorder)beside).TakeKeyboard();
            foot.Children.Add(beside);
        }
        Children.Add(foot);
    }

    public void EndTyping()
    {
        if (Window.GetWindow(this) is NoticeWindow w) w.Typing(false);
    }

    public int Options => options.Count;

    /// The answer is on its way: what was picked and typed stays as it was sent.
    public bool Locked
    {
        set
        {
            IsEnabled = IsHitTestVisible = !value;
            box.IsReadOnly = value;
        }
    }

    public string Answer => CardQuestions.Joined(asked, Enumerable.Range(0, options.Count).Where(i => options[i].Chosen), typed ? box.Text : null);

    public void Pick(int at)
    {
        if (!IsEnabled || at < 0 || at >= options.Count) return;
        if (asked.Multi) options[at].Chosen = !options[at].Chosen;
        else
        {
            for (int i = 0; i < options.Count; i++) options[i].Chosen = i == at;
            typed = false;
            box.Foreground = Theme.P.TextFaint; // keep a draft, but it is no longer the answer
        }
        changed();
    }
}
