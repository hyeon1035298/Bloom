using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Bloom.Ai;
using Bloom.App;

namespace Bloom.Ui;

/// The cards of one answer that stay as they are while its words are drawn again: a line unfolded stays open, the ring of
/// a running command goes on turning, and a question keeps what was picked and typed. Each is made anew only when it is
/// about something else.
internal sealed class AnswerCards
{
    private WorkFold? fold;
    private RunningCard? running;
    private ChangedFilesCard? changed;
    private (string Request, QuestionCard Card)? question;

    /// The question shown now; null once the answer has none.
    public QuestionCard? Question => question?.Card;

    public WorkFold Fold(AnswerWork work, IReadOnlyList<string> tools, bool streaming)
    {
        fold ??= new WorkFold();
        fold.Show(work, tools, streaming);
        return Out(fold);
    }

    public RunningCard Running(RunningCommand command)
    {
        if (running?.Shows(command) != true) running = new RunningCard(command);
        return Out(running);
    }

    public ChangedFilesCard Changed(ChangedFiles files)
    {
        if (changed?.Shows(files) != true) changed = new ChangedFilesCard(files);
        return Out(changed);
    }

    public QuestionCard Ask(T3Question asked, WaitTone by, Action<IReadOnlyDictionary<string, string>> answer)
    {
        if (question is not { } now || now.Request != asked.RequestId) question = (asked.RequestId, new QuestionCard(new CardQuestions(asked.Items, answer), by));
        var card = question.Value.Card;
        card.Keep();
        return Out(card);
    }

    /// The answer has no question any more.
    public void Answered() => question = null;

    /// Out of the answer they are drawn in, which goes: a card left in it would hold all of it. They come back as they are
    /// once the answer is drawn again.
    public void Leave()
    {
        foreach (var card in new FrameworkElement?[] { fold, running, changed, Question })
            if (card is not null) Out(card);
    }

    /// Taken out of the answer drawn before this one.
    private static T Out<T>(T card) where T : FrameworkElement
    {
        if (card.Parent is Panel before) before.Children.Remove(card);
        return card;
    }
}
