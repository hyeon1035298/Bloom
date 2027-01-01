using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// A job's 작업 기록 (a LabChat), in a pane over the canvas, with room for a composer under it (Foot). Marks are plain words;
/// a running step shows the AI's thinking faint under '생각', what it writes in a code box, and a line with its time and
/// how long ago output last came; an ended step folds to one line that opens on a click (a failed one stays open with
/// its error, work done here with nothing written has only its line). The user's words stand on the right under the time they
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
    private readonly MinimizedWatch window;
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
        var edge = new PartLine(upright: true) { HorizontalAlignment = HorizontalAlignment.Right };
        SetRowSpan(edge, 2);
        Children.Add(edge);
        tick.Tick += (_, _) => Live();
        window = new MinimizedWatch(this, Tick);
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
    private void Tick() => tick.IsEnabled = live.Count > 0 && IsVisible && !window.Minimized;

    private void Live()
    {
        foreach (var step in live) step.Update();
    }

    private FrameworkElement Row(LabChatEntry e, LabChat c)
    {
        FrameworkElement row = e.Kind switch
        {
            LabChatEntry.MarkKind => TagWords(e.Text),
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
        var t = Theme.T(Hangul.KeepAll(Tr("채팅 기록 없음", "No chat history")), TextSize.Aside, Theme.P.TextFaint, Theme.Regular, false);
        t.TextWrapping = TextWrapping.Wrap;
        t.HorizontalAlignment = HorizontalAlignment.Center;
        t.TextAlignment = TextAlignment.Center;
        t.Margin = new Thickness(8, 12, 8, 0);
        return t;
    }

    private static TextBlock TagWords(string text)
    {
        var t = Theme.T(text, TextSize.Aside, Theme.P.TextFaint, Theme.Regular);
        t.ToolTip = text;
        return t;
    }

    private static TextBlock Clock(string text)
    {
        var time = PickerSpace.Note(text);
        time.HorizontalAlignment = HorizontalAlignment.Right;
        return time;
    }

    /// The user's words on the right under the time they were sent, the files' names under them.
    private static FrameworkElement User(LabChatEntry e)
    {
        var col = new StackPanel();
        var time = Clock(e.At.ToLocalTime().ToString("t", Culture));
        time.Margin = new Thickness(0, 2, 0, Gap);
        col.Children.Add(time);
        var inside = new StackPanel();
        if (e.Text.Length > 0) inside.Children.Add(Words(e.Text, TextSize.Row, Theme.P.Text));
        if (e.Files is { Count: > 0 } files)
        {
            var names = Theme.T(string.Join(", ", files), TextSize.Aside, Theme.P.TextDim, Theme.Regular);
            names.Margin = new Thickness(0, e.Text.Length > 0 ? 4 : 0, 0, 0);
            inside.Children.Add(names);
        }
        col.Children.Add(new SmoothBorder
        {
            Child = inside,
            Look = b => b.Background = Theme.P.Selected,
            Role = () => WideAnswer.QuestionCorners,
            Padding = new Thickness(12, 8, 12, 9),
            HorizontalAlignment = HorizontalAlignment.Right,
            MaxWidth = BubbleMax,
        });
        return col;
    }

    private static FrameworkElement Reply(LabChatEntry e) => e.Error is { } failed ? Words(failed, TextSize.Aside, Theme.P.Warn) : Words(e.Text, TextSize.Row, Theme.P.Text);

    private static TextBlock Words(string text, double size, System.Windows.Media.Brush ink)
    {
        var t = Theme.T(Hangul.KeepAll(text), size, ink, Theme.Regular, false);
        t.TextWrapping = TextWrapping.Wrap;
        t.LineHeight = size * 1.55;
        return t;
    }

    /// A step has a fixed place for its mark and clock, even as its output grows.
    private static DockPanel StepLine(FrameworkElement mark, string name, TextBlock time, TextBlock? arrow = null, string? note = null)
    {
        var row = new DockPanel { Height = PickerSpace.Row };
        mark.VerticalAlignment = VerticalAlignment.Center;
        mark.Margin = new Thickness(0, 0, 9, 0);
        row.Children.Add(mark);
        time.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(time, Dock.Right);
        row.Children.Add(time);
        if (arrow is not null)
        {
            arrow.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(arrow, Dock.Right);
            row.Children.Add(arrow);
        }
        row.Children.Add(ToolWords.Name(name));
        if (!string.IsNullOrEmpty(note))
        {
            var detail = TagWords(note);
            detail.Margin = new Thickness(8, 0, 0, 0);
            row.Children.Add(detail);
        }
        return row;
    }

    /// An ended step opens if it wrote something or failed. A failure starts open with its reason first.
    private FrameworkElement Ended(LabChatEntry e)
    {
        bool failed = e.End == LabStatus.Failed;
        string action = e.Name ?? "";
        string name = e.End switch
        {
            LabStatus.Failed => Tr($"{action} 실패", $"{action} failed"),
            LabStatus.Stopped => Tr($"{action} 정지됨", $"{action} stopped"),
            _ => Tr($"{action} 끝", $"{action} done"),
        };
        var mark = failed ? Theme.Glyph(G.Warning, 16, Theme.P.Warn)
            : e.End == LabStatus.Stopped ? Theme.Glyph(G.Stop, 16, Theme.P.TextDim) : Theme.Glyph(G.Check, 16, Theme.P.Ok);
        var parts = new List<string>();
        if (e.Text.Length > 0) parts.Add(LabChatText.LinesLabel(LabChatText.CountLines(e.Text)));
        if (e.Note is { Length: > 0 } note) parts.Add(note);
        string detail = string.Join(", ", parts);
        var time = Clock(LabClock.Of(TimeSpan.FromSeconds(e.Took)));
        bool canOpen = failed || e.Text.Length > 0 || !string.IsNullOrEmpty(e.Thinking);
        var chevron = canOpen ? Theme.Glyph(G.Down, 9, Theme.P.TextFaint) : null;
        var line = StepLine(mark, name, time, chevron, detail);
        if (chevron is null) return line;

        var fold = StudioLook.Hovered(new StudioButton
        {
            Child = line,
            Background = Brushes.Transparent,
            Role = () => Radii.Row,
            ToolTip = $"{name}, {time.Text}" + (detail.Length > 0 ? ", " + detail : ""),
        });
        var box = new StackPanel();
        box.Children.Add(fold);
        void Paint(bool open)
        {
            chevron.Text = (open ? G.Up : G.Down).ToString();
            if (box.Children.Count > 1) box.Children.RemoveAt(1);
            if (open) box.Children.Add(Body(e));
        }
        Paint(failed ? !folded.Contains(e) : opened.Contains(e));
        fold.IsOn = () => box.Children.Count > 1;
        fold.Bind(() =>
        {
            bool open = box.Children.Count == 1;
            if (failed && open) folded.Remove(e);
            else if (failed) folded.Add(e);
            else if (open) opened.Add(e);
            else opened.Remove(e);
            Paint(open);
            InvokeBorder.Toggled(fold, open);
        });
        return box;
    }

    /// An opened step: the model it asked, its error, what it thought and what it wrote.
    private static StackPanel Body(LabChatEntry e)
    {
        var col = new StackPanel { Margin = new Thickness(2, 8, 2, 0) };
        if (e.Error is { Length: > 0 } error)
        {
            var why = Words(error, TextSize.Aside, Theme.P.Warn);
            why.Margin = new Thickness(0, 0, 0, 8);
            col.Children.Add(why);
        }
        if (Model(e) is { } model)
        {
            var who = TagWords(model);
            who.Margin = new Thickness(0, 0, 0, 6);
            col.Children.Add(who);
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

    /// "Opus 5.5, 더 높음" (null for work done here).
    private static string? Model(LabChatEntry e) =>
        e.Model is { } model ? AiModels.WithLevel(AiModels.Name(model), AiModels.HasEffort(model) ? e.Effort : null) : null;

    /// The AI's thinking: faint, wrapped, under a small '생각' tag.
    private static StackPanel Thinking(out LabChatText text)
    {
        var col = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        var tag = TagWords(Tr("생각", "Thinking"));
        tag.Margin = new Thickness(0, 0, 0, 4);
        col.Children.Add(tag);
        text = new LabChatText(false, TextSize.Aside, Theme.P.TextFaint);
        col.Children.Add(text);
        return col;
    }

    /// What the AI writes, in fixed-width type in a box headed with 쓰는 중 (or 쓴 글) and its lines.
    private static SmoothBorder Code(bool writing, out LabChatText text, out TextBlock lines)
    {
        var head = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.Children.Add(Theme.T(writing ? LabStep.WritingNow : Tr("응답", "Response"), TextSize.Aside, Theme.P.TextDim, Theme.Regular));
        lines = Theme.T("", TextSize.Aside, Theme.P.TextDim, Theme.Regular);
        SetColumn(lines, 1);
        head.Children.Add(lines);
        text = new LabChatText(true, TextSize.Aside, Theme.P.TextDim);
        var col = new StackPanel();
        col.Children.Add(head);
        col.Children.Add(text);
        return new SmoothBorder
        {
            Child = col,
            Background = Theme.P.Code,
            Role = () => Radii.Raised,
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
        private readonly TextBlock codeLines, line, time;
        private string? status;
        private DateTime? lastOutput;
        private int version = -1;

        public LiveStep(LabStep step)
        {
            this.step = step;
            var e = step.Entry;
            if (Model(e) is { } model)
            {
                var head = TagWords(model);
                head.Margin = new Thickness(0, 0, 0, Gap);
                Root.Children.Add(head);
            }
            thinkingBox = Thinking(out thinking);
            thinkingBox.Visibility = Visibility.Collapsed;
            Root.Children.Add(thinkingBox);
            codeBox = Code(true, out code, out codeLines);
            codeBox.Visibility = Visibility.Collapsed;
            Root.Children.Add(codeBox);
            time = Clock("");
            Root.Children.Add(StepLine(new WorkRing(16, 2, Theme.P.TextDim), e.Name ?? "", time));
            line = Words("", TextSize.Aside, Theme.P.TextDim);
            Root.Children.Add(line);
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
            var now = DateTime.UtcNow;
            string elapsed = LabClock.Of(now - step.Entry.At);
            if (time.Text != elapsed) time.Text = elapsed;
            string text = LiveLine(step.Entry, status, lastOutput, now);
            if (line.Text != text) line.Text = text;
            line.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    /// What the step is doing and when it last wrote. Before any output, 응답 기다리는 중.
    private static string LiveLine(LabChatEntry e, string? status, DateTime? lastOutput, DateTime now)
    {
        var parts = new List<string>();
        if (status is not null) parts.Add(status);
        else if (e.Model is not null) parts.Add(Tr("응답 기다리는 중", "Waiting for reply"));
        if (lastOutput is { } at)
        {
            var ago = now - at;
            parts.Add(ago.TotalSeconds < 1 ? Tr("방금 출력", "Output just now") : ago.TotalSeconds < 60
                ? Tr($"마지막 출력 {(int)ago.TotalSeconds}초 전", $"Last output {(int)ago.TotalSeconds}s ago")
                : Tr($"마지막 출력 {(int)ago.TotalMinutes}분 전", $"Last output {(int)ago.TotalMinutes}m ago"));
        }
        return string.Join(", ", parts);
    }
}
