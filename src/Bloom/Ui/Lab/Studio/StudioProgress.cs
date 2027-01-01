using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// A run under way in the right column: each step with its mark, what it ended with and its time, the whole time at the
/// head, and under them the last lines of what the AI writes. Read from the job's 작업 기록 (LabChat), and only while it
/// can be seen.
internal sealed class StudioProgress : StackPanel
{
    private const double StepHeight = 30, MarkWidth = 24;

    /// Lines of the writing shown, and how much of its end is looked at for them.
    private const int CodeLines = 7, CodeTail = 1200;

    private static readonly TimeSpan Every = TimeSpan.FromMilliseconds(250);

    private readonly LabChat chat;
    private readonly StackPanel steps = new();
    private readonly TextBlock whole = StudioRow.Meta("");
    private readonly TextBlock code = Theme.T("", 12, Theme.P.TextDim, Theme.Regular, false);
    private readonly SmoothBorder codeBox;
    private readonly StringBuilder written = new();
    private readonly DispatcherTimer tick = new() { Interval = Every };
    private readonly MinimizedWatch window;
    private readonly Func<LabChatEntry, string?> noteOf;
    private LabStep? step;
    private TextBlock? clock;
    private int read, version = -1;
    private DateTime began;

    /// `noteOf`: words after a step's name that its entry does not have ("1회차"); null for none.
    public StudioProgress(LabSession s, Func<LabChatEntry, string?>? noteOf = null)
    {
        this.noteOf = noteOf ?? (_ => null);
        chat = LabChat.Of(s);
        Children.Add(steps);
        code.FontFamily = Theme.Mono;
        code.LineHeight = 19;
        code.TextTrimming = TextTrimming.None;
        codeBox = new SmoothBorder { Background = Theme.P.SegWell, Role = () => Radii.Raised, Padding = new Thickness(11, 9, 6, 10), Margin = new Thickness(0, 12, 0, 0), Child = code, ClipToBounds = true, Visibility = Visibility.Collapsed };
        Children.Add(codeBox);
        tick.Tick += (_, _) => Now();
        window = new MinimizedWatch(this, Tick);
        chat.Changed += Build;
        IsVisibleChanged += OnVisible;
        Build();
    }

    /// The whole time so far, for the head's end.
    public FrameworkElement Whole => whole;

    /// The job it stands for is let go.
    public void Let()
    {
        window.Stop();
        IsVisibleChanged -= OnVisible;
        tick.Stop();
        chat.Changed -= Build;
    }

    private void OnVisible(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsVisible) Build();
        else tick.Stop();
    }

    private void Tick() => tick.IsEnabled = step is not null && IsVisible && !window.Minimized;

    private void Build()
    {
        steps.Children.Clear();
        clock = null;
        var entries = chat.RunSteps;
        var running = entries.Select(e => chat.Live(e)).LastOrDefault(s => s is not null);
        if (!ReferenceEquals(running, step))
        {
            step = running;
            written.Clear();
            read = 0;
            version = -1;
        }
        if (entries.Count > 0) began = entries[0].At;
        foreach (var e in entries) steps.Children.Add(Line(e));
        Now();
        Tick();
    }

    private FrameworkElement Line(LabChatEntry e)
    {
        bool live = e.End is null;
        var row = new DockPanel { Height = StepHeight };
        FrameworkElement mark = live ? new WorkRing(13, 2, Theme.P.Text) : e.End == LabStatus.Done ? Theme.Glyph(G.Check, 11, Theme.P.Ok) : Theme.Glyph(G.Close, 10, Theme.P.Warn);
        mark.VerticalAlignment = VerticalAlignment.Center;
        mark.HorizontalAlignment = HorizontalAlignment.Left;
        row.Children.Add(new Border { Width = MarkWidth, Child = mark });
        var time = StudioRow.Meta(live ? "" : LabClock.Of(TimeSpan.FromSeconds(e.Took)));
        if (live) clock = time;
        DockPanel.SetDock(time, Dock.Right);
        row.Children.Add(time);
        row.Children.Add(Theme.T(e.Name ?? "", TextSize.Row, Theme.P.Text, live ? Theme.Semi : Theme.Medium, false));
        var note = StudioRow.Meta(e.Note ?? noteOf(e) ?? (e.Text.Length > 0 && e.Model is not null ? LabChatText.LinesLabel(LabChatText.CountLines(e.Text)) : ""));
        note.TextTrimming = TextTrimming.CharacterEllipsis;
        note.Margin = new Thickness(9, 1, 6, 0);
        note.ToolTip = e.Error;
        row.Children.Add(note);
        return row;
    }

    /// The clocks, and the pieces that came since the last look.
    private void Now()
    {
        if (step is not { } s)
        {
            codeBox.Visibility = Visibility.Collapsed;
            whole.Text = "";
            return;
        }
        var now = DateTime.UtcNow;
        whole.Text = Span(now - began);
        if (clock is not null) clock.Text = LabClock.Of(now - s.Entry.At);
        var state = s.Read(int.MaxValue, read);
        if (state.Version == version) return;
        version = state.Version;
        read += state.Text.Length;
        written.Append(state.Text);
        if (written.Length > 2 * CodeTail) written.Remove(0, written.Length - CodeTail);
        string tail = Tail(written.ToString());
        code.Text = tail;
        codeBox.Visibility = tail.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// The last lines with something in them.
    internal static string Tail(string text)
    {
        var lines = text.Replace("\r", "").Split('\n').Where(l => l.Trim().Length > 0).ToList();
        return string.Join("\n", lines.Skip(Math.Max(0, lines.Count - CodeLines)));
    }

    /// "4분 23초".
    internal static string Span(TimeSpan t) => t.TotalMinutes < 1
        ? Tr($"{(int)t.TotalSeconds}초", $"{(int)t.TotalSeconds}s")
        : Tr($"{(int)t.TotalMinutes}분 {t.Seconds}초", $"{(int)t.TotalMinutes}m {t.Seconds}s");
}
