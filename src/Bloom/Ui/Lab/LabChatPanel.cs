using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// 실험 채팅 (a LabChat) beside a started experiment's screen, with the composer under it (Foot). Marks are small pills;
/// a running step shows the AI's thinking faint under '생각', what it writes in a code box, and a line with its time and
/// how long ago output last came; an ended step folds to one line that opens on a click (a failed one stays open with
/// its error, work done here with nothing written is a pill). The user's words stand on the right under the time they
/// were sent, the replies on the left. The view follows the end unless the user has scrolled up from it.
internal sealed class LabChatPanel : Grid
{
    /// The column's width beside the screen.
    public const double ColumnWidth = 320;

    private const double Pad = 14, Gap = 9, BubbleMax = 236;
    private static readonly TimeSpan LiveEvery = TimeSpan.FromMilliseconds(150);

    private readonly StackPanel list = new() { Margin = new Thickness(Pad, Pad, Pad, 8) };
    private readonly ScrollViewer scroll;
    private readonly Border foot = new();
    private readonly DispatcherTimer tick = new() { Interval = LiveEvery };
    private readonly HashSet<LabChatEntry> opened = new(), folded = new();
    private readonly List<LiveStep> live = new();
    private LabChat? chat;
    private bool follow = true;

    public LabChatPanel()
    {
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        scroll = new ScrollViewer
        {
            Content = list,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false,
            Template = Launcher.ThinScroll(),
        };
        scroll.ScrollChanged += OnScroll;
        Children.Add(scroll);
        SetRow(foot, 1);
        Children.Add(foot);
        var edge = new Border { BorderBrush = Theme.P.Line, BorderThickness = new Thickness(0, 0, 1, 0), IsHitTestVisible = false };
        SetRowSpan(edge, 2);
        Children.Add(edge);
        tick.Tick += (_, _) => Live();
        IsVisibleChanged += (_, _) => Tick();
    }

    /// The composer under the chat (null: it stands elsewhere).
    public FrameworkElement? Foot
    {
        get => foot.Child as FrameworkElement;
        set => foot.Child = value;
    }

    /// The chat shown (null: none); it is drawn again whenever it changes.
    public void Show(LabChat? next)
    {
        if (ReferenceEquals(chat, next)) return;
        if (chat is not null) chat.Changed -= Build;
        chat = next;
        opened.Clear();
        folded.Clear();
        follow = true;
        if (chat is not null) chat.Changed += Build;
        Build();
    }

    private void Build()
    {
        list.Children.Clear();
        live.Clear();
        if (chat is { } c)
        {
            var entries = c.Entries;
            if (entries.Count == 0) list.Children.Add(Empty());
            foreach (var e in entries) list.Children.Add(Row(e, c));
        }
        Live();
        Tick();
        if (follow) Dispatcher.BeginInvoke(scroll.ScrollToEnd, DispatcherPriority.Loaded);
    }

    /// A scroll by the user stops following above the end and starts again at it; a chat that grew is followed.
    private void OnScroll(object sender, ScrollChangedEventArgs e)
    {
        if (e.ExtentHeightChange == 0 && e.ViewportHeightChange == 0) follow = scroll.VerticalOffset >= scroll.ScrollableHeight - 2;
        else if (follow) scroll.ScrollToEnd();
    }

    /// The live steps are read every LiveEvery while one runs and the chat can be seen.
    private void Tick() => tick.IsEnabled = live.Count > 0 && IsVisible;

    private void Live()
    {
        foreach (var step in live) step.Update();
    }

    private FrameworkElement Row(LabChatEntry e, LabChat c)
    {
        FrameworkElement row = e.Kind switch
        {
            LabChatEntry.MarkKind => Pill(e.Text),
            LabChatEntry.UserKind => User(e),
            LabChatEntry.ReplyKind => Reply(e),
            _ when c.Live(e) is { } step => Running(step),
            _ => Ended(e),
        };
        row.Margin = new Thickness(0, 0, 0, Gap);
        return row;
    }

    private static FrameworkElement Empty()
    {
        var t = Theme.T(Hangul.KeepAll(Tr("채팅 기록 없음", "No chat history")), 12, Theme.P.TextFaint, Theme.Regular, false);
        t.TextWrapping = TextWrapping.Wrap;
        t.HorizontalAlignment = HorizontalAlignment.Center;
        t.TextAlignment = TextAlignment.Center;
        t.Margin = new Thickness(8, 12, 8, 0);
        return t;
    }

    /// A small centred pill: a mark, work done here, when the user wrote.
    private static SmoothBorder Pill(string text)
    {
        var t = Theme.T(text, 11.5, Theme.P.TextFaint, Theme.Regular);
        return new SmoothBorder
        {
            Child = t,
            Background = Theme.P.Key,
            Role = () => Radii.Control(11, 22),
            Padding = new Thickness(10, 3, 10, 4),
            HorizontalAlignment = HorizontalAlignment.Center,
            ToolTip = text,
        };
    }

    /// The user's words on the right under the time they were sent, the files' names under them.
    private static FrameworkElement User(LabChatEntry e)
    {
        var col = new StackPanel();
        var time = Pill(e.At.ToLocalTime().ToString("t", Culture));
        time.Margin = new Thickness(0, 2, 0, Gap);
        col.Children.Add(time);
        var inside = new StackPanel();
        if (e.Text.Length > 0) inside.Children.Add(Words(e.Text, 13, Theme.P.Text));
        if (e.Files is { Count: > 0 } files)
        {
            var names = Theme.T(string.Join(", ", files), 11.5, Theme.P.TextDim, Theme.Regular);
            names.Margin = new Thickness(0, e.Text.Length > 0 ? 4 : 0, 0, 0);
            inside.Children.Add(names);
        }
        col.Children.Add(new SmoothBorder
        {
            Child = inside,
            Background = Theme.P.UserBubble,
            Role = () => Radii.Card(12),
            Padding = new Thickness(12, 8, 12, 9),
            HorizontalAlignment = HorizontalAlignment.Right,
            MaxWidth = BubbleMax,
        });
        return col;
    }

    private static FrameworkElement Reply(LabChatEntry e) => e.Error is { } failed ? Words(failed, 13, Theme.P.Danger) : Words(e.Text, 13, Theme.P.Text);

    private static TextBlock Words(string text, double size, System.Windows.Media.Brush ink)
    {
        var t = Theme.T(Hangul.KeepAll(text), size, ink, Theme.Regular, false);
        t.TextWrapping = TextWrapping.Wrap;
        t.LineHeight = size * 1.55;
        return t;
    }

    /// An ended step: a pill when it wrote nothing and did not fail, else its one line, opened on a click (a failed one
    /// opens by itself).
    private FrameworkElement Ended(LabChatEntry e)
    {
        bool failed = e.End == LabStatus.Failed;
        string head = Head(e);
        if (!failed && e.Text.Length == 0 && string.IsNullOrEmpty(e.Thinking)) return Pill(head);
        var label = Theme.T(head, 12, failed ? Theme.P.Danger : Theme.P.Text, Theme.Regular);
        label.VerticalAlignment = VerticalAlignment.Center;
        var chevron = Theme.Glyph(G.Down, 9, Theme.P.TextFaint);
        chevron.VerticalAlignment = VerticalAlignment.Center;
        chevron.Margin = new Thickness(8, 1, 0, 0);
        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.Children.Add(label);
        SetColumn(chevron, 1);
        line.Children.Add(chevron);
        var fold = new SmoothBorder
        {
            Child = line,
            Background = Theme.P.Card,
            BorderBrush = Theme.P.CardLine,
            BorderThickness = new Thickness(1),
            Role = () => Radii.Control(8),
            Padding = new Thickness(10, 7, 10, 8),
            Cursor = Cursors.Hand,
            ToolTip = head,
        };
        var box = new StackPanel();
        box.Children.Add(fold);
        void Paint(bool open)
        {
            chevron.Text = (open ? G.Up : G.Down).ToString();
            while (box.Children.Count > 1) box.Children.RemoveAt(1);
            if (open) box.Children.Add(Body(e));
        }
        Paint(failed ? !folded.Contains(e) : opened.Contains(e));
        fold.MouseEnter += (_, _) => fold.Background = Theme.P.Hover;
        fold.MouseLeave += (_, _) => fold.Background = Theme.P.Card;
        fold.MouseLeftButtonUp += (_, args) =>
        {
            bool open = box.Children.Count == 1;
            if (failed && open) folded.Remove(e);
            else if (failed) folded.Add(e);
            else if (open) opened.Add(e);
            else opened.Remove(e);
            Paint(open);
            args.Handled = true;
        };
        return box;
    }

    /// "쓰기 끝 · 12:40 · 1,180줄 · 고칠 곳 3개".
    private static string Head(LabChatEntry e)
    {
        string name = e.Name ?? "";
        var parts = new List<string>
        {
            e.End switch
            {
                LabStatus.Failed => Tr($"{name} 실패", $"{name} failed"),
                LabStatus.Stopped => Tr($"{name} 정지됨", $"{name} stopped"),
                _ => Tr($"{name} 끝", $"{name} done"),
            },
            LabWorkingPanel.Clock(TimeSpan.FromSeconds(e.Took)),
        };
        if (e.Text.Length > 0) parts.Add(LabChatText.LinesLabel(LabChatText.CountLines(e.Text)));
        if (e.Note is { Length: > 0 } note) parts.Add(note);
        return string.Join(" · ", parts);
    }

    /// An opened step: the model it asked, its error, what it thought and what it wrote.
    private static StackPanel Body(LabChatEntry e)
    {
        var col = new StackPanel { Margin = new Thickness(2, 8, 2, 0) };
        if (Model(e) is { } model)
        {
            var who = Theme.T(model, 11, Theme.P.TextFaint, Theme.Regular);
            who.Margin = new Thickness(0, 0, 0, 6);
            col.Children.Add(who);
        }
        if (e.Error is { Length: > 0 } error)
        {
            var why = Words(error, 12.5, Theme.P.Danger);
            why.Margin = new Thickness(0, 0, 0, 8);
            col.Children.Add(why);
        }
        if (e.Thinking is { Length: > 0 } thought)
        {
            var thinking = Thinking(out var text);
            text.Append(thought);
            col.Children.Add(thinking);
        }
        if (e.Text.Length > 0)
        {
            var code = Code(false, out var text, out var lines);
            text.Append(e.Text);
            lines.Text = LabChatText.LinesLabel(text.Lines);
            col.Children.Add(code);
        }
        return col;
    }

    /// "Opus 5.5 · 더 높음" (null for work done here).
    private static string? Model(LabChatEntry e)
    {
        if (e.Model is not { } model) return null;
        string name = AiModels.Name(model);
        return AiModels.HasEffort(model) && e.Effort is { } effort ? $"{name} · {AiModels.EffortName(effort)}" : name;
    }

    /// The AI's thinking: faint, wrapped, under a small '생각' tag.
    private static StackPanel Thinking(out LabChatText text)
    {
        var col = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        col.Children.Add(new SmoothBorder
        {
            Child = Theme.T(Tr("생각", "Thinking"), 10.5, Theme.P.TextDim, Theme.Regular),
            BorderBrush = Theme.P.CardLine,
            BorderThickness = new Thickness(1),
            Role = () => Radii.Control(5),
            Padding = new Thickness(5, 0, 5, 1),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 4),
        });
        text = new LabChatText(false, 12.5, Theme.P.TextFaint);
        col.Children.Add(text);
        return col;
    }

    /// What the AI writes, in fixed-width type in a box headed with 쓰는 중 (or 쓴 글) and its lines.
    private static SmoothBorder Code(bool writing, out LabChatText text, out TextBlock lines)
    {
        var head = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.Children.Add(Theme.T(writing ? LabStep.WritingNow : Tr("응답", "Response"), 11.5, Theme.P.TextDim, Theme.Regular));
        lines = Theme.T("", 11.5, Theme.P.TextDim, Theme.Regular);
        SetColumn(lines, 1);
        head.Children.Add(lines);
        text = new LabChatText(true, 11.5, Theme.P.TextDim);
        var col = new StackPanel();
        col.Children.Add(head);
        col.Children.Add(text);
        return new SmoothBorder
        {
            Child = col,
            Background = Theme.P.Code,
            BorderBrush = Theme.P.CardLine,
            BorderThickness = new Thickness(1),
            Role = () => Radii.Control(8),
            Padding = new Thickness(10, 8, 10, 9),
            ClipToBounds = true,
            Margin = new Thickness(0, 0, 0, 8),
        };
    }

    /// Every ended step opened, as clicks on their lines would (QA).
    internal void OpenAllForQa()
    {
        if (chat is null) return;
        foreach (var e in chat.Entries)
            if (e.Kind == LabChatEntry.StepKind && e.End is not null) opened.Add(e);
        Build();
    }

    private FrameworkElement Running(LabStep step)
    {
        var view = new LiveStep(step);
        live.Add(view);
        return view.Root;
    }

    /// A running step as it is drawn and kept up to date: the model it asks, then (once they come) the thinking and the
    /// writing, then the turning ring with its line.
    private sealed class LiveStep
    {
        private readonly LabStep step;
        private readonly StackPanel thinkingBox;
        private readonly LabChatText thinking, code;
        private readonly SmoothBorder codeBox;
        private readonly TextBlock codeLines, line;
        private string? status;
        private DateTime? lastOutput;
        private int version = -1;

        public LiveStep(LabStep step)
        {
            this.step = step;
            var e = step.Entry;
            if (Model(e) is { } model)
            {
                var head = Pill($"{e.Name} · {model}");
                head.Margin = new Thickness(0, 0, 0, Gap);
                Root.Children.Add(head);
            }
            thinkingBox = Thinking(out thinking);
            thinkingBox.Visibility = Visibility.Collapsed;
            Root.Children.Add(thinkingBox);
            codeBox = Code(true, out code, out codeLines);
            codeBox.Visibility = Visibility.Collapsed;
            Root.Children.Add(codeBox);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new WorkRing(11, 1.6, Theme.P.Accent) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 7, 0) });
            line = Theme.T("", 11.5, Theme.P.TextDim, Theme.Regular);
            line.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(line);
            Root.Children.Add(row);
        }

        public StackPanel Root { get; } = new();

        /// The pieces that came since the last look, and the line's clock.
        public void Update()
        {
            var s = step.Read(thinking.Length, code.Length);
            if (s.Version != version)
            {
                version = s.Version;
                if (s.Thinking.Length > 0)
                {
                    thinking.Append(s.Thinking);
                    thinkingBox.Visibility = Visibility.Visible;
                }
                if (s.Text.Length > 0)
                {
                    code.Append(s.Text);
                    codeBox.Visibility = Visibility.Visible;
                    codeLines.Text = LabChatText.LinesLabel(code.Lines);
                }
                status = s.Status;
                lastOutput = s.LastOutput;
            }
            string text = LiveLine(step.Entry, status, lastOutput);
            if (line.Text != text) line.Text = text;
        }
    }

    /// "쓰기 3:12 · 쓰는 중 · 마지막 출력 1초 전"; before any output from an AI, 응답 기다리는 중.
    private static string LiveLine(LabChatEntry e, string? status, DateTime? lastOutput)
    {
        var now = DateTime.UtcNow;
        var parts = new List<string> { $"{e.Name} {LabWorkingPanel.Clock(now - e.At)}" };
        if (status is not null) parts.Add(status);
        else if (e.Model is not null) parts.Add(Tr("응답 기다리는 중", "Waiting for reply"));
        if (lastOutput is { } at)
        {
            var ago = now - at;
            parts.Add(ago.TotalSeconds < 1 ? Tr("방금 출력", "Output just now") : ago.TotalSeconds < 60
                ? Tr($"마지막 출력 {(int)ago.TotalSeconds}초 전", $"Last output {(int)ago.TotalSeconds}s ago")
                : Tr($"마지막 출력 {(int)ago.TotalMinutes}분 전", $"Last output {(int)ago.TotalMinutes}m ago"));
        }
        return string.Join(" · ", parts);
    }
}
