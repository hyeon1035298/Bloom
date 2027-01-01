using System;
using System.Windows;
using System.Windows.Controls;
using Bloom.Core;

namespace Bloom.Ui;

/// A choice between the whole backup and just its notes. Both use the same comparison and make
/// the same safety copy. With no notes to bring back the ordinary restore question is enough.
internal static class BackupRestore
{
    private const int PageSize = 6;
    private const double Width = 568;

    /// True for just the notes, false for everything, null to leave the copy alone.
    internal static bool? Ask(Window? owner, string when, NoteRestore? notes, bool notesOnly)
    {
        string title = Tr("백업에서 되돌리기", "Restore from Backup");
        string all = Tr($"{when}에 만든 백업으로 되돌립니다. 설정, 즐겨찾기, 사용자 명령, 사용 기록이 그때 상태로 바뀝니다. 메모도 그때 내용으로 돌아가며, 그 뒤에 쓴 메모는 남습니다. 지운 AI 채팅은 첨부 파일 없이 돌아옵니다.", $"Restore the backup from {when}. Settings, favorites, custom commands, and usage history change to what they were then. Notes also return to what they were, and notes written since then remain. Deleted AI chats return without their attachments.");
        string safety = Tr("지금 상태를 먼저 백업하므로 다시 돌아올 수 있습니다.", "The current state is backed up first, so you can come back to it.");
        var restore = (Tr("되돌리기", "Restore"), MessageBoxResult.OK);
        var cancel = (Tr("취소", "Cancel"), MessageBoxResult.Cancel);
        if (notes is not { Changes: true })
        {
            if (notesOnly)
            {
                // A new comparison must never turn a notes-only choice into a full restore.
                ConfirmWindow.Tell(owner, Tr("메모", "Notes"), Tr("변경 없음.", "Unchanged."));
                return null;
            }
            return ConfirmWindow.Ask(owner, title, all + "\n\n" + safety, restore, cancel) == MessageBoxResult.OK ? false : null;
        }

        var body = new StackPanel { Margin = new Thickness(0, 16, 0, 0) };
        var scope = new Segmented([("all", Tr("전체", "All")), ("notes", Tr("메모", "Notes"))],
            notesOnly ? "notes" : "all", form: SegmentedForm.Line)
        { HorizontalAlignment = HorizontalAlignment.Left };
        scope.TakeKeyboard(arrows: true);
        var top = new Grid();
        top.Children.Add(scope);
        var date = Theme.T(when, 13, Theme.P.TextDim);
        date.HorizontalAlignment = HorizontalAlignment.Right;
        date.VerticalAlignment = VerticalAlignment.Center;
        top.Children.Add(date);
        body.Children.Add(top);
        var detail = TutorialParts.Lines(Theme.T(Hangul.KeepAll(all), 13, Theme.P.TextDim), 20);
        detail.TextWrapping = TextWrapping.Wrap;
        detail.Margin = new Thickness(0, 10, 0, 0);
        void Explain(string value) => detail.Visibility = value == "all" ? Visibility.Visible : Visibility.Collapsed;
        scope.Picked += Explain;
        Explain(scope.Value);
        body.Children.Add(detail);
        body.Children.Add(Comparison(notes));
        return ConfirmWindow.Ask(owner, title, safety, body, Width, restore, cancel) == MessageBoxResult.OK ? scope.Value == "notes" : null;
    }

    // One page of controls even for years of notes. Changes come first; notes left as they are
    // occupy a single column across both sides of the comparison.
    private static FrameworkElement Comparison(NoteRestore notes)
    {
        string replace = Tr("덮어쓰기", "Overwrite"), add = Tr("추가", "Add"), keep = Tr("데이터 유지", "Keep Data");
        var panel = new StackPanel();
        var summary = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        summary.Children.Add(Theme.T(Tr("메모", "Notes"), 14, Theme.P.Text, Theme.Semi));
        var counts = Theme.T($"{replace} {notes.Replaced.Count}    {add} {notes.Added.Count}    {keep} {notes.Kept.Count}", TextSize.Aside, Theme.P.TextDim);
        counts.HorizontalAlignment = HorizontalAlignment.Right;
        summary.Children.Add(counts);
        panel.Children.Add(summary);
        var rows = new StackPanel();
        panel.Children.Add(rows);
        int at = 0, total = notes.Result.Items.Count;
        FrameworkElement? previous = null, next = null;
        TextBlock? position = null;
        if (total > PageSize)
        {
            previous = TutorialParts.Link(Tr("이전", "Previous"), () => Show(at - PageSize));
            next = TutorialParts.Link(Tr("다음", "Next"), () => Show(at + PageSize));
            position = Theme.T("", 12, Theme.P.TextDim);
            var navigation = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            next.HorizontalAlignment = HorizontalAlignment.Right;
            position.HorizontalAlignment = HorizontalAlignment.Center;
            navigation.Children.Add(previous);
            navigation.Children.Add(position);
            navigation.Children.Add(next);
            panel.Children.Add(navigation);
        }
        void Show(int start)
        {
            if (start < 0 || start >= total) return;
            at = start;
            rows.Children.Clear();
            int end = Math.Min(at + PageSize, total);
            rows.Children.Add(Row("", Tr("바꾸기 전", "Before"), Tr("바꾼 후", "After"), heading: true));
            for (int i = at; i < end; i++)
            {
                int added = i - notes.Replaced.Count;
                if (added < 0)
                {
                    var (before, after) = notes.Replaced[i];
                    rows.Children.Add(Row(replace, Caption(before, after), Caption(after, before)));
                }
                else if (added < notes.Added.Count) rows.Children.Add(Row(add, "", Caption(notes.Added[added])));
                else rows.Children.Add(Row(keep, Caption(notes.Kept[added - notes.Added.Count]), null));
            }
            if (previous is null || next is null || position is null) return;
            previous.Visibility = at > 0 ? Visibility.Visible : Visibility.Hidden;
            next.Visibility = end < total ? Visibility.Visible : Visibility.Hidden;
            position.Text = $"{at + 1}–{end} / {total}";
        }
        Show(0);
        return new SmoothBorder
        {
            Child = panel,
            Role = () => Radii.Raised,
            Background = Theme.P.Card,
            BorderBrush = Theme.P.CardLine,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(14),
            Margin = new Thickness(0, 16, 0, 0),
        };
    }

    private static FrameworkElement Row(string action, string before, string? after, bool heading = false)
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(94) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition());
        void Cell(int column, string text)
        {
            var label = TutorialParts.Lines(Theme.T(text, heading || column == 0 ? TextSize.Aside : TextSize.Note,
                heading || column == 0 ? Theme.P.TextDim : Theme.P.Text), heading ? 21 : 27);
            if (column > 0) label.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(label, column);
            if (column == 1 && after is null) Grid.SetColumnSpan(label, 2);
            row.Children.Add(label);
        }
        Cell(0, action);
        Cell(1, before);
        if (after is not null) Cell(2, after);
        return row;
    }

    // A long heading can hide a change at the end, just as an identical one can hide a body edit.
    private static string Caption(Note note, Note? other = null)
    {
        const int Context = 6, Limit = 100;
        static string Part(string text, int start)
        {
            if (start > 0 && start < text.Length && char.IsLowSurrogate(text[start])) start--;
            int end = Math.Min(start + Limit, text.Length);
            if (end < text.Length && char.IsHighSurrogate(text[end - 1])) end--;
            return (start > 0 ? "…" : "") + text[start..end].ReplaceLineEndings(" ");
        }
        string title = note.Title;
        string? previous = other?.Title;
        int shared = previous is null || title == previous ? 0 : title.AsSpan().CommonPrefixLength(previous);
        string text = Part(title, Math.Max(0, shared - Context));
        if (other is not null && title == previous && note.Text != other.Text)
        {
            int offset = note.Text.AsSpan().CommonPrefixLength(other.Text);
            text += "\n" + Part(note.Text, Math.Max(0, offset - Context));
        }
        return note.Pinned ? Tr("고정됨", "Pinned") + "  " + text : text;
    }
}
