using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shell;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// Work and results are links back to the conversation. In particular, a path from a remote checkpoint is a
/// label, not a file on this PC. A linked T3 thread keeps the account assigned by its own host.
internal sealed class ChatDetailPanel : Border
{
    private const double LeftPad = 15, RightPad = 24, Gap = 10, Words = 13, Small = 12;
    private const double Step = 29, FileRow = 34, Mark = 14, ResultLine = 19;
    private const int FileLimit = 5, PreviewLength = 180;

    private readonly Action<ChatMessage> jump;
    private readonly TextBlock title = Heading("");
    private readonly StackPanel activity = new(), results = new(), limits = new();
    private readonly Border afterActivity = Rule();
    private readonly SmoothBorder hide;
    private readonly ScrollViewer scroll;
    private ChatDetail shown;
    private (string Name, string? Kind, SideUsage? Usage, bool Linked) account;
    private bool left, mono, dirty;

    public StackPanel Caption { get; } = new() { Orientation = Orientation.Horizontal };

    public ChatDetailPanel(double barHeight, double end, Action close, Action<ChatMessage> jump, Action settings)
    {
        this.jump = jump;
        Width = ChatLayout.Detail;
        Visibility = Visibility.Collapsed;
        BorderBrush = Theme.P.Rule;
        BorderThickness = new Thickness(1, 0, 0, 0);
        var all = new Grid();
        all.RowDefinitions.Add(new RowDefinition { Height = new GridLength(barHeight) });
        all.RowDefinitions.Add(new RowDefinition());
        var head = new DockPanel { Margin = new Thickness(LeftPad, 0, end, 0) };
        DockPanel.SetDock(Caption, Dock.Right);
        head.Children.Add(Caption);
        hide = ToolUi.Button(G.Close, Tr("닫기", "Close"), close);
        WindowChrome.SetIsHitTestVisibleInChrome(hide, true);
        AutomationProperties.SetName(hide, Tr("자세히", "Details") + " · " + Tr("닫기", "Close"));
        hide.Width = hide.Height = HeadKey.Height;
        hide.Margin = new Thickness(4, 0, 8, 0);
        DockPanel.SetDock(hide, Dock.Right);
        head.Children.Add(hide);
        head.Children.Add(title);
        all.Children.Add(head);

        var body = new StackPanel { Margin = new Thickness(LeftPad, 0, RightPad, 20) };
        body.Children.Add(activity);
        body.Children.Add(afterActivity);
        body.Children.Add(results);
        body.Children.Add(limits);
        string name = Tr("AI 계정", "AI Accounts");
        var accounts = Key(Line(G.Settings, name, null), name, settings);
        accounts.HorizontalAlignment = HorizontalAlignment.Left;
        accounts.Margin = new Thickness(-6, 16, 0, 0);
        body.Children.Add(accounts);
        scroll = ToolUi.Scroll(body);
        Grid.SetRow(scroll, 1);
        all.Children.Add(scroll);
        Child = all;
    }

    public void InvalidateLook() => dirty = true;

    public void Show(ChatDetail now)
    {
        if (!dirty && shown == now) return;
        if (shown.Answer != now.Answer || shown.Question != now.Question) scroll.ScrollToTop();
        bool refresh = dirty || !shown.Useful;
        bool redrawResults = refresh || !shown.SameResults(now);
        int focus = activity.IsKeyboardFocusWithin ? FocusedActivity() : -1;
        shown = now;
        dirty = false;
        activity.Children.Clear();
        if (redrawResults) results.Children.Clear();
        if (!now.Useful)
        {
            limits.Children.Clear();
            return;
        }
        title.Text = now.Failed ? TaskTone.Failed : now.Streaming && !now.Reply && !now.Approval ? TaskTone.Running : Tr("작업", "Work");
        title.ToolTip = title.Text;
        Progress(now);
        if (redrawResults) Results(now);
        afterActivity.Visibility = activity.Children.Count > 0 && results.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (refresh) RefreshUsage(true);
        if (focus >= 0)
        {
            int index = Math.Min(focus, activity.Children.Count - 1);
            if (index < 0 || !activity.Children[index].Focus()) hide.Focus();
        }
    }

    private int FocusedActivity()
    {
        for (int i = 0; i < activity.Children.Count; i++)
            if (activity.Children[i].IsKeyboardFocusWithin) return i;
        return -1;
    }

    private void Progress(ChatDetail now)
    {
        if (now.Answer is not { } answer) return;
        if (now.Work?.Words is { Length: > 0 } summary)
        {
            var words = Theme.T(Hangul.KeepAll(summary), Words, Theme.P.TextDim);
            words.TextWrapping = TextWrapping.Wrap;
            words.LineHeight = 20;
            words.Margin = new Thickness(0, 0, 0, 5);
            activity.Children.Add(words);
        }
        bool previous = false;
        Add(now.Recent.First);
        Add(now.Recent.Second);
        Add(now.Recent.Last);
        if (now.Reply || now.Approval)
            Row(Theme.Glyph(now.Reply ? G.Chat : G.Shield, Mark, Theme.P.Warn), now.Reply ? TaskTone.Reply : TaskTone.Approval);
        else if (now.Streaming)
            Row(new WorkRing(Mark, 1.5, Theme.P.Accent), now.Status ?? (now.Writing ? Tr("쓰는 중…", "Writing…") : Tr("생각하는 중…", "Thinking…")));

        void Add(string? line)
        {
            if (string.IsNullOrWhiteSpace(line)) return;
            bool done = line[0] == '✓' || line[0] == 'ℹ' && now.Work is not null;
            FrameworkElement icon = done
                ? new Border
                {
                    Background = Theme.P.TextFaint,
                    CornerRadius = new CornerRadius(Mark / 2),
                    Child = Theme.Glyph(G.Check, 9, Theme.P.Solid),
                }
                : Theme.Glyph(line[0] == '✕' ? G.Close : G.Info, 12, Theme.P.TextFaint);
            Row(icon, line[0] is '✓' or '✕' or 'ℹ' ? line[1..].TrimStart() : line);
        }

        void Row(FrameworkElement icon, string label)
        {
            var row = new DockPanel();
            icon.Width = icon.Height = Mark;
            var track = new Grid { Width = Mark, Height = Step, Margin = new Thickness(1, 0, Gap + 1, 0) };
            if (previous)
                track.Children.Add(new Border
                {
                    Width = 1,
                    Height = Step - Mark,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, -(Step - Mark) / 2, 0, 0),
                    Background = Theme.P.Rule,
                    IsHitTestVisible = false,
                });
            previous = true;
            track.Children.Add(icon);
            row.Children.Add(track);
            string text = ToolText.Line(label);
            row.Children.Add(Theme.Label(text, Words, Theme.P.TextFaint, ellipsis: true));
            var key = Key(row, text, () => jump(answer));
            key.MinHeight = Step;
            activity.Children.Add(key);
        }
    }

    private void Results(ChatDetail now)
    {
        if (now.Answer is { } answer)
        {
            var changed = now.Work?.Changed;
            var excerpt = now.Result is { } text ? Excerpt(text) : "";
            if (excerpt.Length > 0 || changed is not null || answer.Files is { Count: > 0 })
            {
                results.Children.Add(Heading(Tr("결과", "Result")));
                if (excerpt.Length > 0) results.Children.Add(Preview(answer, excerpt));
                if (changed is not null)
                {
                    int count = changed.Files.Count;
                    string summary = changed.Cut ? Tr($"바뀐 파일 {count}개 이상", $"{count}+ files changed")
                        : count == 1 ? Tr("바뀐 파일 1개", "1 file changed") : Tr($"바뀐 파일 {count}개", $"{count} files changed");
                    results.Children.Add(Key(Line(G.Pen, summary, Delta(changed.Added, changed.Removed)), summary, () => jump(answer)));
                    for (int i = 0; i < Math.Min(FileLimit, count); i++)
                    {
                        var file = changed.Files[i];
                        FileLink(answer, file.Path, Delta(file.Added, file.Removed), changed: true);
                    }
                    More(answer, count);
                }
                Files(answer);
            }
        }
        if (now.Question is { } question && (question.Files is { Count: > 0 } || question.Image is not null))
        {
            if (results.Children.Count > 0) results.Children.Add(Rule());
            results.Children.Add(Heading(Tr("파일", "Files")));
            if (question.Image is not null)
            {
                string name = Tr("Bloom Lens 화면", "Bloom Lens capture");
                results.Children.Add(Key(Line(G.Screen, name, null), name, () => jump(question)));
            }
            Files(question);
        }
    }

    private static string Delta(int added, int removed) => $"+{added:N0}  −{removed:N0}";

    private void Files(ChatMessage message)
    {
        if (message.Files is not { Count: > 0 } files) return;
        for (int i = 0; i < Math.Min(FileLimit, files.Count); i++)
            FileLink(message, files[i], Path.GetExtension(files[i]).TrimStart('.').ToUpperInvariant());
        More(message, files.Count);
    }

    private void FileLink(ChatMessage message, string path, string tail, bool changed = false)
    {
        string name = Path.GetFileName(path);
        var key = Key(Line(G.Document, name, tail), name, () => jump(message));
        if (changed) key.ToolTip = path;
        results.Children.Add(key);
    }

    private void More(ChatMessage message, int count)
    {
        if (count <= FileLimit) return;
        string label = Tr("자세히", "Details") + $"  +{count - FileLimit}";
        results.Children.Add(Key(Line(G.Chat, label, null), label, () => jump(message)));
    }

    /// The full message renders Markdown. This link shows only its opening paragraph, never
    /// a broken table, raw heading marks or the URL behind a link.
    internal static string Excerpt(string text)
    {
        const int scan = PreviewLength * 4;
        int end = Math.Min(text.Length, scan);
        if (end > 0 && char.IsHighSurrogate(text[end - 1])) end--;
        string plain = MarkdownText.Plain(text[..end]);
        var excerpt = new System.Text.StringBuilder();
        foreach (string raw in plain.Split('\n'))
        {
            string line = raw.Trim();
            if (line.StartsWith('|') && line.EndsWith('|'))
            {
                if (line.All(c => c is '-' or ':' or '|' or ' ')) continue;
                line = string.Join("  ", line.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
            }
            if (line.Length == 0)
            {
                if (excerpt.Length > 0) break;
                continue;
            }
            if (excerpt.Length > 0) excerpt.AppendLine();
            excerpt.Append(line);
            if (excerpt.Length > PreviewLength) break;
        }
        if (excerpt.Length <= PreviewLength) return excerpt.ToString();
        int count = char.IsHighSurrogate(excerpt[PreviewLength - 1]) ? PreviewLength - 1 : PreviewLength;
        return excerpt.ToString(0, count) + "…";
    }

    private FrameworkElement Preview(ChatMessage answer, string excerpt)
    {
        var words = Theme.T(Hangul.KeepAll(excerpt.Trim()), Words, Theme.P.TextDim);
        words.TextWrapping = TextWrapping.Wrap;
        words.LineHeight = ResultLine;
        words.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        words.MaxHeight = ResultLine * 4;
        var card = new InvokeBorder(() => jump(answer))
        {
            Child = words,
            Margin = new Thickness(0, Gap, 0, Gap),
            Padding = new Thickness(14, 12, 14, 14),
            Role = () => Radii.Block,
            BorderBrush = Theme.P.CardLine,
            BorderThickness = new Thickness(1),
            Background = Theme.P.Pane,
        };
        AutomationProperties.SetName(card, excerpt);
        card.MouseEnter += (_, _) => card.Background = Theme.P.PaneOver;
        card.MouseLeave += (_, _) => card.Background = Theme.P.Pane;
        card.TakePointer();
        card.TakeKeyboard();
        return card;
    }

    public void Account(string name, string? kind, SideUsage? usage, bool linked)
    {
        if (account == (name, kind, usage, linked)) return;
        account = (name, kind, usage, linked);
        RefreshUsage(true);
    }

    public void RefreshUsage(bool force = false)
    {
        bool single = Settings.Current.UsageLogo == "mono";
        if (!shown.Useful || !force && left == Settings.Current.UsageLeft && mono == single) return;
        left = Settings.Current.UsageLeft;
        mono = single;
        limits.Children.Clear();
        if (account.Linked && account.Usage is null) return;
        UsageSays[] readings = account.Linked ? [] : UsageParts.Readings();
        if (!account.Linked && readings.Length == 0) return;
        limits.Children.Add(Rule());
        limits.Children.Add(Heading(Tr("AI 사용량", "AI Usage")));
        if (!account.Linked)
        {
            foreach (var reading in readings)
            {
                var main = reading.Page!.Main;
                var line = new DockPanel { Margin = new Thickness(0, 14, 4, 6), ToolTip = reading.Tip };
                var number = Theme.T(main.Percent + "%", Words, Theme.P.Text, Theme.Medium, false);
                Typography.SetNumeralAlignment(number, FontNumeralAlignment.Tabular);
                DockPanel.SetDock(number, Dock.Right);
                line.Children.Add(number);
                var icon = UsageParts.Mark(reading, Mark);
                icon.Margin = new Thickness(0, 0, 8, 0);
                line.Children.Add(icon);
                line.Children.Add(Theme.Label(reading.Title, Words, Theme.P.TextDim, ellipsis: true));
                limits.Children.Add(line);
                var rail = GaugeBar.Compact(main.Share, main.Level);
                rail.Margin = new Thickness(0, 0, 4, 0);
                limits.Children.Add(rail);
            }
            return;
        }
        var usage = account.Usage!;
        var mark = AiMark.Of(account.Kind, 15);
        mark.Margin = new Thickness(0, 0, 8, 0);
        var name = Theme.T(account.Name, Words, Theme.P.TextDim);
        name.ToolTip = account.Name;
        limits.Children.Add(new DockPanel { Margin = new Thickness(0, 12, 0, 0), Children = { mark, name } });
        Limit(usage.Main);
        if (usage.Other is { } other) Limit(other);
    }

    private void Limit(UsageLimit limit)
    {
        if (!double.IsFinite(limit.Percent)) return;
        var say = UsageSay.Of(limit, null, left, DateTime.Now);
        var line = new DockPanel { Margin = new Thickness(0, 9, 4, 0), ToolTip = say.Tip };
        var number = Theme.T(say.Percent + "%", Small, Theme.P.Text, Theme.Medium, false);
        Typography.SetNumeralAlignment(number, FontNumeralAlignment.Tabular);
        number.Margin = new Thickness(Gap, 0, 0, 0);
        DockPanel.SetDock(number, Dock.Right);
        line.Children.Add(number);
        line.Children.Add(Theme.T(SideUsage.Counted(say.Label, left), Words, Theme.P.TextDim));
        limits.Children.Add(line);
        var rail = GaugeBar.Compact(say.Share, say.Level);
        rail.Margin = new Thickness(0, 5, 4, 4);
        limits.Children.Add(rail);
    }

    private static TextBlock Heading(string label) => Theme.T(label, Words, Theme.P.Text, Theme.Medium);

    private static Border Rule() => new() { Height = 1, Margin = new Thickness(0, 16, 0, 16), Background = Theme.P.Rule };

    private static DockPanel Line(char glyph, string name, string? detail)
    {
        var row = new DockPanel();
        if (!string.IsNullOrEmpty(detail))
        {
            var tail = Theme.T(detail, Small, Theme.P.TextFaint);
            tail.MaxWidth = 116;
            tail.Margin = new Thickness(Gap, 0, 0, 0);
            DockPanel.SetDock(tail, Dock.Right);
            row.Children.Add(tail);
        }
        var mark = Theme.Glyph(glyph, Mark, Theme.P.TextFaint);
        mark.Margin = new Thickness(0, 0, Gap, 0);
        row.Children.Add(mark);
        row.Children.Add(Theme.Label(name, Words, Theme.P.Text, ellipsis: true));
        return row;
    }

    private static InvokeBorder Key(FrameworkElement part, string label, Action action)
    {
        var key = new InvokeBorder(action)
        {
            Child = part,
            MinHeight = FileRow,
            Margin = new Thickness(-6, 0, -6, 0),
            Padding = new Thickness(6, 0, 6, 0),
            Role = () => Radii.Control(FileRow),
            ToolTip = label,
        };
        AutomationProperties.SetName(key, label);
        key.TakePointer(plane: true);
        key.TakeKeyboard();
        return key;
    }
}
