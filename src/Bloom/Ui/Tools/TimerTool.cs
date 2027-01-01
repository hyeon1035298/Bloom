using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// 타이머 · 알림: the running timer that ends first (TimerStage), then the length as "00일 00시간 10분 00초" (▲ ▼, the
/// wheel, the arrow keys or digits), what it is for underneath, and 시작; with no length set the line is read in words
/// ("10분", "금요일 3시 회의"). Below, the others waiting with the time left.
internal sealed class TimerTool : ITool
{
    private readonly StackPanel list = new() { Margin = new Thickness(6, 5, 6, 8) };
    private readonly Grid line = new() { Margin = new Thickness(Side, 6, Side, 0) };
    private readonly Border stagePlace = new();
    private TimerStage stage;
    private readonly ToastCard toast = new() { Margin = ToolUi.ToastRoom };
    private readonly TextBox input, days, hours, minutes, seconds;
    private readonly TextBlock note;
    private readonly DispatcherTimer tick = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly MinimizedWatch window;
    private bool closed;

    /// From the body's sides to what is written on it.
    private const double Side = 15;

    public string Key => "timers";
    public string Name => Tr("타이머와 알림", "Timers and reminders");
    public char Glyph => G.Stopwatch;
    public FrameworkElement View { get; }
    public FrameworkElement? Head => null;
    public string? State => null;

    public TimerTool()
    {
        // each number's well keeps 2 of its own round it
        var units = new UniformGrid { Columns = 4, Margin = new Thickness(Side - 2, 10, Side - 2, 0) };
        units.SizeChanged += (_, e) => units.Columns = e.NewSize.Width >= 4 * 58 ? 4 : 2;
        days = Unit(units, Tr("일", "days"), 99);
        hours = Unit(units, Tr("시간", "hr"), 23);
        minutes = Unit(units, Tr("분", "min"), 59);
        seconds = Unit(units, Tr("초", "sec"), 59);
        line.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        line.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        string example = Tr("예) 25분 집중, 금요일 3시 회의", "e.g. 25m focus, Friday 3 PM call");
        var (field, box) = ToolUi.Field(example, TextSize.Aside);
        box.FontSize = 14;
        field.Height = ActionButton.StepHeight;
        field.ToolTip = example;
        ((SmoothBorder)field).Role = () => Radii.Control(ActionButton.StepHeight);
        ((SmoothBorder)field).Padding = new Thickness(8, 0, 8, 0);
        input = box;
        line.Children.Add(field);
        var start = ActionButton.Step(Tr("시작", "Start"), Start);
        start.MinWidth = 64;
        start.HorizontalAlignment = HorizontalAlignment.Right;
        start.Margin = new Thickness(ActionButton.Gap, 0, 0, 0);
        start.ToolTip = "Enter";
        System.Windows.Automation.AutomationProperties.SetAcceleratorKey(start, "Enter");
        ((InvokeBorder)start).TakeKeyboard();
        Grid.SetColumn(start, 1);
        line.Children.Add(start);
        // Measure the empty field once, not its contents as the user types.
        TextOptions.SetTextFormattingMode(line, TextFormattingMode.Display);
        line.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double together = line.DesiredSize.Width - line.Margin.Left - line.Margin.Right;
        line.SizeChanged += (_, e) =>
        {
            bool stack = e.NewSize.Width < together;
            Grid.SetColumnSpan(field, stack ? 2 : 1);
            Grid.SetRow(start, stack ? 1 : 0);
            start.Margin = stack ? new Thickness(0, ActionButton.Gap, 0, 0) : new Thickness(ActionButton.Gap, 0, 0, 0);
        };

        note = Theme.T("", TextSize.Aside, Theme.P.TextFaint, ellipsis: false);
        note.TextWrapping = TextWrapping.Wrap; // what to type instead stands at its end
        note.Margin = new Thickness(Side, 6, Side, 0);
        note.Visibility = Visibility.Collapsed;
        stagePlace.Child = stage = new TimerStage(Cancel);
        var editor = new StackPanel { Children = { stagePlace, units, line, note, RuledRows.Line(new Thickness(Side, 12, Side, 0)) } };
        View = new Grid { Children = { ToolUi.WithList(editor, ToolUi.Scroll(list)), toast } };
        input.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Enter) return;
            e.Handled = true;
            if (!e.IsRepeat) Start();
        };
        // typing or turning again: the last word goes
        input.TextChanged += (_, _) => Heard();
        tick.Tick += (_, _) => Tick();
        window = new MinimizedWatch(View, Watch);
        View.IsVisibleChanged += (_, _) => Watch();
        Timers.Changed += OnChanged;
        UiStyle.Changed += Dress;
        Fill();
    }

    /// The digits are made in the weight the style writes figures in.
    private void Dress()
    {
        stagePlace.Child = stage = new TimerStage(Cancel);
        Fill();
    }

    private void Cancel(TimerEntry t)
    {
        if (Timers.Remove(t.Id) is { } back) toast.SayUndo(Tr("취소됨", "Cancelled"), back);
    }

    private void OnChanged() => View.Dispatcher.BeginInvoke(Fill);

    // The alarms run independently. Only a visible countdown needs a display tick.
    private void Watch()
    {
        if (closed || shown.Count == 0 && !Counts || !View.IsVisible || window.Minimized) tick.Stop();
        else if (!tick.IsEnabled)
        {
            Tick();
            tick.Start();
        }
    }

    /// A line under the field (what started, or what it couldn't read) until the next change.
    private void Say(string text)
    {
        note.Text = Core.Hangul.KeepAll(text);
        note.Visibility = Visibility.Visible;
    }

    private TimeSpan Length => new(Value(days), Value(hours), Value(minutes), Value(seconds));

    private void Passed(DateTime due) => Say(Tr($"지난 시각입니다 ({Timers.WhenText(due)}). 다가올 시각을 입력하세요", $"That time has passed ({Timers.WhenText(due)}). Type a time that is still ahead"));

    private void Heard()
    {
        // With a length set the line is only a label, even if it happens to name a day.
        if (Length == TimeSpan.Zero && TimeParse.Read(input.Text, timerField: true) is { Length: null } ask)
        {
            if (ask.Passed) Passed(ask.Due);
            else Say(ask.Repeat is { } repeat ? TimerWords.Next(repeat, ask.Due) : TimerWords.When(ask.Due));
        }
        else note.Visibility = Visibility.Collapsed;
    }

    /// 시작: the length set above, for what the line says (the units stay for the next one); with none set, the line
    /// in words.
    private void Start()
    {
        string text = input.Text.Trim();
        var length = Length;
        if (length > TimeSpan.Zero)
        {
            var end = Timers.After(length);
            Timers.Add("timer", text.Length > 0 ? text : Tr($"{Timers.DurationText(length)} 타이머", $"{Timers.DurationText(length)} timer"), end);
            input.Clear();
            Say(Tr($"타이머 시작, {Timers.WhenText(end)} 종료", $"Timer started, ends at {Timers.WhenText(end)}"));
            return;
        }
        if (text.Length == 0)
        {
            Say(Tr("시간을 맞추거나 ‘10분’, ‘오후 3시 회의’처럼 입력하세요", "Set a duration or type like '10m' or 'Meeting at 3 PM'"));
            return;
        }
        // "10" alone reads as minutes here: this line only ever starts timers
        if (int.TryParse(text, out int n) && n is > 0 and <= 1440) text += Tr("분", " min");
        // this line only starts timers and reminders, so a time needs no 타이머 / 알림 word ("10분 회의", "오후 3시 회의")
        if (TimeParse.Read(text, timerField: true) is not { } ask)
        {
            Say(Tr("시간을 인식하지 못했습니다. 위에서 시간을 맞추거나 ‘10분’, ‘오후 3시 회의’처럼 입력하세요", "Could not recognize time. Set a time above or type '10m' or 'Meeting at 3 PM'"));
            return;
        }
        if (ask.Passed)
        {
            Passed(ask.Due);
            return;
        }
        var due = ask.StartDue;
        Timers.Add(ask.Kind, ask.Label, due, ask.Repeat);
        input.Clear();
        Say(TimerWords.Started(ask, due));
    }

    /// One unit of the length in its own column: a number with its name after it ("10분") that ▲ ▼, the wheel and the
    /// arrow keys change (wrapping past 0 and `max`), digits replace, and Enter starts.
    private TextBox Unit(UniformGrid units, string name, int max)
    {
        var box = DigitBox.Make("00", 2, TextSize.Row, Theme.Semi, 20);
        System.Windows.Automation.AutomationProperties.SetName(box, name);
        box.Tag = max;
        void Step(int by)
        {
            box.Text = ((Value(box) + by + max + 1) % (max + 1)).ToString("00");
            box.SelectAll();
        }
        box.PreviewKeyDown += (_, e) =>
        {
            switch (e.Key)
            {
                case System.Windows.Input.Key.Up: Step(1); break;
                case System.Windows.Input.Key.Down: Step(-1); break;
                case System.Windows.Input.Key.Enter:
                    if (!e.IsRepeat) Start();
                    break;
                default: return;
            }
            e.Handled = true;
        };
        box.TextChanged += (_, _) => Heard();
        // a click selects the number, so typing replaces it
        box.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (box.IsKeyboardFocusWithin) return;
            box.Focus();
            e.Handled = true;
        };
        box.GotKeyboardFocus += (_, _) => box.SelectAll();
        box.LostKeyboardFocus += (_, _) => box.Text = Value(box).ToString("00");

        var arrows = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        arrows.Children.Add(Arrow(G.Up, $"{name} +1", () => Step(1)));
        arrows.Children.Add(Arrow(G.Down, $"{name} −1", () => Step(-1)));
        var label = Theme.T(name, TextSize.Aside, Theme.P.TextDim, ellipsis: false);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        var unit = new Grid { Margin = new Thickness(2, 0, 0, 0), Children = { label, arrows } };
        var reading = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Children = { box, unit } };
        var well = new SmoothBorder
        {
            Background = Theme.P.Well,
            Height = ActionButton.StepHeight,
            Role = () => Radii.Control(ActionButton.StepHeight),
            Child = reading,
            Cursor = Cursors.IBeam,
            Margin = new Thickness(2),
        };
        // Both faces reserve the same space, so the digits stay put on hover and while tabbing.
        void Face()
        {
            bool show = well.IsMouseOver || well.IsKeyboardFocusWithin;
            label.Visibility = show ? Visibility.Hidden : Visibility.Visible;
            arrows.Visibility = show ? Visibility.Visible : Visibility.Hidden;
        }
        Face();
        well.MouseEnter += (_, _) => Face();
        well.MouseLeave += (_, _) => Face();
        well.IsKeyboardFocusWithinChanged += (_, _) => Face();
        well.MouseLeftButtonDown += (_, _) => box.Focus();
        well.MouseWheel += (_, e) =>
        {
            Step(e.Delta > 0 ? 1 : -1);
            e.Handled = true;
        };
        units.Children.Add(well);
        return box;
    }

    /// A ▲ or ▼ beside a unit's number.
    private static SmoothBorder Arrow(char glyph, string tip, Action click)
    {
        var b = new InvokeBorder(click) { Width = 24, Height = ActionButton.StepHeight / 2, Role = () => Radii.Key, ToolTip = tip, Child = Theme.Glyph(glyph, 8, Theme.P.TextDim) };
        b.TakePointer(plane: true); // the well would take the focus to the number
        return b;
    }

    /// A unit's number: 0 when empty, its most (Tag) at most.
    private static int Value(TextBox box) => int.TryParse(box.Text, out int v) ? Math.Clamp(v, 0, (int)box.Tag) : 0;

    /// The stage has a timer that is not paused: something on it changes by itself.
    private bool Counts => stagePlace.Tag is TimerEntry { PausedLeft: null };

    /// Every second: only the time left changes (the rows stay, so a button under the mouse stays lit).
    private void Tick()
    {
        stage.Tick();
        foreach (var (t, left) in shown) left.Text = Timers.LeftText(t.Left);
    }

    private readonly System.Collections.Generic.List<(TimerEntry t, TextBlock left)> shown = new();

    private void Fill()
    {
        if (closed) return;
        list.Children.Clear();
        shown.Clear();
        var waiting = Timers.WithPaused.ToList();
        var first = Timers.Featured(waiting);
        if (first is not null) waiting.Remove(first);
        stagePlace.Tag = first;
        stage.Show(first);
        if (waiting.Count == 0 && first is null)
            list.Children.Add(EmptyState.Small(Tr("진행 중인 타이머와 알림 없음", "No active timers or reminders")));
        foreach (var t in waiting) list.Children.Add(Line(t));
        Watch();
    }

    /// One that waits under the stage: what it is for with the time left at the end of the line, when it comes, and its steps.
    private SmoothBorder Line(TimerEntry t)
    {
        bool paused = t.PausedLeft is not null;
        var left = ToolLine.End(Timers.LeftText(t.Left));
        left.Foreground = Theme.P.TextDim;
        left.Margin = new Thickness(8, 0, 0, 0);
        shown.Add((t, left));
        DockPanel.SetDock(left, Dock.Right);
        var detail = ToolLine.Detail(paused ? Tr("타이머", "Timer") + Tr(" (멈춤)", " (Paused)") : TimerWords.Brief(t));
        if (t.Repeat is not null)
        {
            detail.Text = Core.Hangul.KeepAll(detail.Text);
            detail.TextWrapping = TextWrapping.Wrap;
        }
        var words = new StackPanel { Children = { new DockPanel { Children = { left, ToolLine.Name(t.Label) } }, detail } };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        string id = t.Id;
        if (paused) buttons.Children.Add(ToolUi.Button(Music.PlayerGlyph.Play, Tr("계속", "Resume"), () => Timers.SetPaused(id, false)));
        buttons.Children.Add(ToolUi.Button(G.Add, Tr("5분 더", "+5 min"), () => Timers.Extend(t, TimeSpan.FromMinutes(5))));
        buttons.Children.Add(ToolUi.Button(G.Close, t.Repeat is null ? Tr("취소", "Cancel") : TimerWords.StopRepeat, () => Cancel(t)));
        var row = ToolUi.Row(ToolLine.Make(ToolLine.Glyph(t.Kind == "timer" ? G.Stopwatch : G.Bell), words, buttons), null);
        row.ToolTip = paused ? t.Label : $"{t.Label}, {TimerWords.When(t)}";
        return row;
    }

    /// The keyboard goes to 분 (shown for the AI beside a chat, it stays in the chat).
    public void FocusFirst() => minutes.Dispatcher.BeginInvoke(() =>
    {
        if (Window.GetWindow(minutes) is { IsActive: false }) return;
        minutes.Focus();
        Keyboard.Focus(minutes);
    }, DispatcherPriority.Input);

    public void Closed()
    {
        closed = true;
        window.Stop();
        tick.Stop();
        Timers.Changed -= OnChanged;
        UiStyle.Changed -= Dress;
    }
}
