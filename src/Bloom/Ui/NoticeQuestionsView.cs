using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Bloom.App;

namespace Bloom.Ui;

/// A notice has room for one question at a time. Moving between them keeps the actual fields and choices,
/// but only the current page is in the tree. The terminal gets one answer, after the last page.
internal sealed class NoticeQuestionsView : StackPanel
{
    private readonly Notice notice;
    private readonly CardQuestions asked;
    private readonly QuestionPart?[] pages;
    private readonly Decorator page = new();
    private readonly SmoothBorder back;
    private readonly Panel other;
    private int at;
    private bool sent;

    public NoticeQuestionsView(Notice notice)
    {
        this.notice = notice;
        asked = notice.Questions!;
        pages = new QuestionPart?[asked.Items.Count];
        back = ActionButton.Make(Tr("이전", "Previous"), false, () => Show(at - 1));
        other = NoticeWindow.Choices(notice.Buttons, back);
        other.Margin = new Thickness(0, 12, 0, 0);
        Children.Add(page);
        Children.Add(other);
        Show(0);
    }

    private void Show(int index)
    {
        if (sent || index < 0 || index >= pages.Length) return;
        if (page.Child is QuestionPart leaving) leaving.EndTyping();
        at = index;
        back.Visibility = at > 0 ? Visibility.Visible : Visibility.Collapsed;
        other.Visibility = at > 0 || notice.Buttons is { Count: > 0 } ? Visibility.Visible : Visibility.Collapsed;
        page.Child = pages[at] ??= Make(at);
        Restyles.PutBack(page.Child);
    }

    private QuestionPart Make(int index)
    {
        var item = asked.Items[index];
        var title = CardWords.Title(item.Text, wrap: true);
        title.Margin = new Thickness(0, 0, 0, 2);
        string? progress = pages.Length == 1 ? null : Tr($"{pages.Length}개 중 {index + 1}번째", $"{index + 1} of {pages.Length}");
        var status = CardWords.Words(TaskTone.Reply, TaskTone.WaitingInk, notice.Tool, notice.Badge, progress);
        var seat = ChatStrip.Tile(AiMark.Of(AiMark.KindOfTool(notice.Tool), 18), Theme.P.Selected);
        seat.ToolTip = notice.Detail;
        var head = new ChatStrip(seat, title, status) { MinHeight = ChatStrip.Seat };
        seat.VerticalAlignment = VerticalAlignment.Top;
        string label = index < pages.Length - 1 ? Tr("다음", "Next") : Tr("답하기", "Reply");
        var step = ActionButton.Step(label, new Size(76, ActionButton.StepHeight), true, () => Advance(index));
        void Changed()
        {
            bool ready = pages[index]?.Answer.Length > 0;
            step.IsEnabled = ready;
            step.Opacity = ready ? 1 : 0.45;
        }
        var part = new QuestionPart(item, head, step, Changed, () => Advance(index), notice: true);
        Changed();
        return part;
    }

    private void Advance(int index)
    {
        if (sent || index != at || pages[at]!.Answer.Length == 0) return;
        if (at < pages.Length - 1)
        {
            Show(at + 1);
            return;
        }
        var given = new Dictionary<string, string>();
        for (int i = 0; i < pages.Length; i++) given[asked.Items[i].Text] = pages[i]!.Answer;
        sent = true;
        IsEnabled = false;
        asked.Answer(given);
    }
}
