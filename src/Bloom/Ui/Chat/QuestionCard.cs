using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Bloom.App;

namespace Bloom.Ui;

/// What an AI asks in a conversation: its questions one under the other, each with cards to pick from and a box to write
/// an answer in, and 답하기, which sends them together once every question has one. The number keys pick in the first
/// question still open.
internal sealed class QuestionCard : Decorator
{
    private const double Waits = 0.45, BetweenQuestions = 20;

    private readonly CardQuestions asked;
    private readonly List<QuestionPart> parts = new();
    private readonly SmoothBorder send;
    private bool sent;

    public QuestionCard(CardQuestions asked, WaitTone by)
    {
        this.asked = asked;
        send = ActionButton.Step(Tr("답하기", "Reply"), new Size(92, ActionButton.StepHeight), true, () => Send());
        var all = new StackPanel();
        for (int i = 0; i < asked.Items.Count; i++)
        {
            var item = asked.Items[i];
            var head = i == 0 ? (FrameworkElement)by.Head(item.Text, WaitTone.Reply, asked.Items.Count > 1)
                : CardWords.Title(item.Text, true, 14.5, 20);
            var part = new QuestionPart(item, head, i == asked.Items.Count - 1 ? send : null, Changed, () => Send());
            if (i > 0) part.Margin = new Thickness(0, BetweenQuestions, 0, 0);
            parts.Add(part);
            all.Children.Add(part);
        }
        Child = WaitTone.Around(all);
        Changed();
    }

    /// Every question has an answer.
    public bool Complete => parts.All(p => p.Answer.Length > 0);

    /// The option with this number picked in the first question without an answer (the last one once all have): false
    /// when it has no such option.
    public bool Pick(int number)
    {
        if (sent || parts.Count == 0) return false;
        var part = parts.FirstOrDefault(p => p.Answer.Length == 0) ?? parts[^1];
        if (number < 1 || number > part.Options) return false;
        part.Pick(number - 1);
        return true;
    }

    /// The answers sent; false while one is missing.
    public bool Send()
    {
        if (sent || !Complete) return false;
        Hold(true);
        send.Opacity = Waits;
        var given = new Dictionary<string, string>();
        for (int i = 0; i < parts.Count; i++) given[asked.Items[i].Text] = parts[i].Answer;
        asked.Answer(given);
        return true;
    }

    /// The answers did not get there: what was picked and typed can be changed and sent again.
    public void AskAgain()
    {
        Hold(false);
        Changed();
    }

    private void Hold(bool on)
    {
        sent = on;
        foreach (var part in parts) part.Locked = on;
    }

    /// The conversation is drawn again round the card: the box being written in keeps the cursor.
    public void Keep()
    {
        if (!IsKeyboardFocusWithin || Keyboard.FocusedElement is not { } typing) return;
        Dispatcher.BeginInvoke(() => Keyboard.Focus(typing), DispatcherPriority.Loaded);
    }

    private void Changed()
    {
        send.IsEnabled = Complete;
        send.Opacity = send.IsEnabled ? 1 : Waits;
    }
}
