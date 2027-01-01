using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Search;

namespace Bloom.Ui;

/// 계산기: the answer while you type (units and currency too, as in the search line); Enter, = or the copy key copies it and
/// keeps the line below, where a click copies it again; the head's 기록 지우기 clears those lines. The keys show where the
/// tool is high enough for them and the kept lines both, and in a wide one the kept lines stand beside the sum.
/// In the launcher (Mode.Calc) the launcher's own line is typed in, with C and ⌫ at its end.
internal sealed class CalcTool : ITool
{
    /// From the body's sides to what is written on it.
    private const double Side = 15;

    /// How high the sum is without its keys, with a line of its own and without one, and the least the kept lines get under
    /// the keys.
    private const double SumHeight = 112, HostedSum = 96, LinesLeast = 100;

    private const double KeyLeast = 32, KeyMost = 54, KeysAbove = 12, KeysBelow = 12;

    /// In the launcher: the keys' most, what stands over and under them there, and the answer's line and its letters where
    /// it fits so large.
    private const double HostedKeyMost = 84, HostedRest = 170, HostedLine = 58, HostedAnswer = 44;

    /// The answer's line, its room before and after it, the copy key included.
    private const double AnswerLine = 38, AnswerEnd = 10, CopyRoom = 36;

    /// From this width on the kept lines go beside the sum.
    private const double Wide = 520;

    /// Below this the kept lines do without their heading.
    private const double HeadingFrom = 76;

    private readonly bool hosted; // in the launcher, whose line is `input`
    private readonly Grid view = new();
    private readonly SmoothBorder sum;
    private readonly CalcKeys keys;
    private readonly DockPanel kept = new();
    private readonly DockPanel heading = new() { Margin = new Thickness(Side + 3, 8, Side, 4) };
    private readonly TextBlock count;
    private readonly StackPanel history = new() { Margin = new Thickness(8, 0, 8, 8) };
    private readonly ScrollViewer scroll;
    private readonly TextBox input;
    private readonly TextBlock answer, detail;
    private readonly DockPanel result;
    private readonly SmoothBorder clearButton, clearLine, eraseButton, copyButton;
    private bool wide;
    private double answerRoom;
    private static IReadOnlyList<CalcAnswer> Lines => CalcHistory.Lines;

    public string Key => "calc";
    public string Name => Tr("계산기", "Calculator");
    public char Glyph => G.Calculator;
    public FrameworkElement View => view;
    public FrameworkElement? Head => hosted ? null : clearButton;
    public string? State => null;

    internal static string Example => Tr("12*3, 5km to mi, 100 usd", "12*3, 5km to mi, 100 usd");

    /// C and ⌫, for the end of the line that is typed in.
    public FrameworkElement Edits { get; }

    /// There is an answer to copy, and what is told when one comes or goes.
    public bool Answers { get; private set; }
    public Action? AnswerChanged { get; init; }

    /// `line`: the launcher's, typed in instead of one of the tool's own. Its Enter comes to Keep by the launcher.
    public CalcTool(TextBox? line = null)
    {
        hosted = line is not null;
        view.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        view.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0) });
        view.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        view.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        clearLine = ToolUi.Button('C', Tr("지우기", "Clear"), () =>
        {
            input!.Clear();
            Focus();
        });
        var letter = Theme.Label("C", 13, Theme.P.TextDim, Theme.Medium, inBorder: true);
        letter.HorizontalAlignment = HorizontalAlignment.Center;
        clearLine.Child = letter;
        eraseButton = ToolUi.Button('\uE750', "Backspace", Erase);
        Edits = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 0, 0, 0), Children = { clearLine, eraseButton } };
        var over = new StackPanel(); // the line, the answer and what is said of it
        if (line is null) over.Children.Add(OwnLine(out line));
        else over.Margin = new Thickness(0, 8, 0, 0);
        input = line;

        answer = Theme.T("", AnswerSize(0), Theme.P.Text, StyleForm.Now.Words.Figure);
        Typography.SetNumeralAlignment(answer, FontNumeralAlignment.Tabular);
        UiStyle.Changed += Dress;
        copyButton = ToolUi.Outlined(ToolUi.Button(G.Copy, Tr("결과 복사", "Copy result"), Keep, Theme.P.Text));
        copyButton.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(copyButton, Dock.Right);
        result = new DockPanel { Height = AnswerLine, Margin = new Thickness(Side, 0, AnswerEnd, 0), Children = { copyButton, answer } };
        detail = Theme.T("", 12, Theme.P.TextFaint);
        detail.Height = 17; // kept while it says nothing, so the keys and the lines under it stay where they are
        detail.Margin = new Thickness(Side, 0, Side, 0);

        keys = new CalcKeys(Write, Keep, Tr("결과 복사", "Copy result"));
        var body = new Grid();
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        over.Children.Add(result);
        over.Children.Add(detail);
        over.Children.Add(RuledRows.Line(new Thickness(Side, 10, Side, 0)));
        body.Children.Add(over);
        var keyPlace = new Border { Margin = new Thickness(Side, KeysAbove, Side, KeysBelow), Child = keys };
        Grid.SetRow(keyPlace, 1);
        body.Children.Add(keyPlace);
        sum = new SmoothBorder { Child = body, Role = () => Radii.Card };
        view.Children.Add(sum);

        var title = Theme.T(Tr("기록", "History"), 12, Theme.P.TextDim, Theme.Medium);
        count = ToolLine.End("");
        clearButton = ToolUi.Button(G.Delete, Tr("기록 지우기", "Clear history"), () =>
        {
            CalcHistory.Clear();
            detail.Text = Tr("기록 삭제 완료", "History cleared");
        });
        if (hosted) // there is no head of a window for it
        {
            clearButton.Margin = new Thickness(6, 0, -8, 0);
            DockPanel.SetDock(clearButton, Dock.Right);
            heading.Children.Add(clearButton);
        }
        DockPanel.SetDock(count, Dock.Right);
        heading.Children.Add(count);
        heading.Children.Add(title);
        DockPanel.SetDock(heading, Dock.Top);
        scroll = ToolUi.Scroll(history);
        kept.Children.Add(heading);
        kept.Children.Add(scroll);
        view.Children.Add(kept);

        view.SizeChanged += (_, e) => Fit(e.NewSize);
        kept.SizeChanged += (_, _) => Headings();
        input.TextChanged += Typed;
        CalcHistory.Changed += Fill;
        Fit(default);
        Fill();
        Show();
    }

    /// The line of a tool in a window of its own.
    private Grid OwnLine(out TextBox box)
    {
        var (line, field, hint) = ToolUi.Bare(Example, 13, Theme.P);
        // while the line is empty its keys are not there, and the example has their room
        Grid.SetColumnSpan(hint, 2);
        Grid.SetColumn(Edits, 1);
        line.Children.Add(Edits);
        line.Height = 28;
        line.Margin = new Thickness(Side - 2, 8, 9, 0); // a field keeps 2 before its first letter
        line.Background = Brushes.Transparent;
        line.Cursor = Cursors.IBeam;
        line.MouseLeftButtonDown += (_, _) => field.Focus();
        field.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Enter) return;
            e.Handled = true;
            Keep();
        };
        box = field;
        return line;
    }

    /// Whether the keys have room, in a body so large with the kept lines under them or beside them; `hosted`: with no line
    /// of its own.
    internal static bool KeysFit(Size body, bool beside, bool hosted = false) =>
        body.Width >= 180 && body.Height >= (hosted ? HostedSum : SumHeight) + KeysAbove + 4 * KeyLeast + KeysBelow + (beside ? 24 : LinesLeast);

    private void Fit(Size body)
    {
        wide = body.Width >= Wide && KeysFit(body, true, hosted);
        bool withKeys = KeysFit(body, wide, hosted), large = hosted && wide;
        view.ColumnDefinitions[1].Width = wide ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        Grid.SetRowSpan(sum, wide ? 2 : 1);
        Grid.SetRow(kept, wide ? 0 : 1);
        Grid.SetRowSpan(kept, wide ? 2 : 1);
        Grid.SetColumn(kept, wide ? 1 : 0);
        // beside something else the sum is a sheet of its own; alone it lies on the tool
        sum.Margin = wide ? new Thickness(12, 12, 4, 12) : default;
        sum.BorderThickness = new Thickness(wide ? 1 : 0);
        sum.BorderBrush = wide ? Theme.P.Rule : null;
        kept.Margin = wide ? new Thickness(0, 8, 4, 0) : default;
        ((FrameworkElement)keys.Parent).Visibility = withKeys ? Visibility.Visible : Visibility.Collapsed;
        // in the launcher the keys grow with it as far as keys go, and the answer stays by the line
        sum.VerticalAlignment = large ? VerticalAlignment.Top : VerticalAlignment.Stretch;
        result.Height = large ? HostedLine : AnswerLine;
        keys.Height = large ? 4 * Math.Clamp(Math.Floor((body.Height - HostedRest) / 4), KeyLeast, HostedKeyMost) : wide ? double.NaN : 4 * KeyLeast;
        keys.MaxHeight = large ? double.PositiveInfinity : 4 * KeyMost;
        keys.VerticalAlignment = wide ? VerticalAlignment.Stretch : VerticalAlignment.Top;
        answerRoom = (wide ? body.Width / 2 - sum.Margin.Left - sum.Margin.Right : body.Width) - Side - AnswerEnd - CopyRoom;
        Resize();
        Headings();
    }

    private void Headings()
    {
        bool some = Lines.Count > 0;
        heading.Visibility = some && kept.ActualHeight >= HeadingFrom ? Visibility.Visible : Visibility.Collapsed;
        if (!some && history.Children.Count > 0) history.Children[0].Visibility = scroll.ActualHeight >= 32 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// The answer's size for how much there is of it.
    private double AnswerSize(int length) => (length, wide) switch
    {
        ( <= 11, true) => 32,
        ( <= 11, _) or ( <= 15, true) => 24,
        ( <= 15, _) => 20,
        _ => 17,
    };

    private void Resize()
    {
        bool large = hosted && wide && TextWidth.Of(answer.Text, HostedAnswer, answer.FontWeight) <= answerRoom;
        answer.FontSize = large ? HostedAnswer : AnswerSize(answer.Text.Length);
    }

    private void Typed(object sender, TextChangedEventArgs e) => Show();

    private void Show()
    {
        var a = Evaluate();
        answer.Text = a?.Value ?? "";
        Resize();
        detail.Text = a?.Detail ?? (input.Text.Trim().Length > 0 && a is null ? Tr("식을 계속 입력하세요", "Continue typing expression") : "");
        clearLine.Visibility = eraseButton.Visibility = input.Text.Length > 0 ? Visibility.Visible : Visibility.Hidden;
        bool answers = a is { Copy.Length: > 0 };
        copyButton.Visibility = answers ? Visibility.Visible : Visibility.Hidden;
        if (answers == Answers) return;
        Answers = answers;
        AnswerChanged?.Invoke();
    }

    private CalcAnswer? Evaluate() => Calculator.Evaluate(input.Text) ?? DateCalc.Evaluate(input.Text) ?? WorldClock.Evaluate(input.Text);

    /// A key of the tool's own writes where the caret is, over what is chosen. A sum just copied is all chosen: a figure
    /// starts the next one, a sign goes on with it.
    private void Write(string key)
    {
        if (CalcKeys.Joins(key) && input.Text.Length > 0 && input.SelectionLength == input.Text.Length) input.Select(input.Text.Length, 0);
        input.SelectedText = key;
        input.Select(input.SelectionStart + input.SelectionLength, 0);
    }

    private void Erase()
    {
        if (input.SelectionLength == 0)
        {
            int at = input.CaretIndex;
            if (at == 0) return;
            int one = at > 1 && char.IsLowSurrogate(input.Text[at - 1]) ? 2 : 1;
            input.Select(at - one, one);
        }
        input.SelectedText = "";
        if (input.Text.Length == 0) Focus();
    }

    /// Copies the answer and keeps the line.
    internal void Keep()
    {
        if (Evaluate() is not { Copy.Length: > 0 } a) return;
        bool ok = CalcHistory.Copy(a);
        Say(Launch.Copied(ok, Tr("복사 완료", "Copied")));
        input.SelectAll();
    }

    private void Say(string text)
    {
        detail.Text = text;
        Announcements.Say(detail, text, "calculator");
    }

    private void Fill()
    {
        history.Children.Clear();
        clearButton.Visibility = Lines.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        count.Text = Tr($"{Lines.Count}개", $"{Lines.Count}");
        Headings();
        if (Lines.Count == 0)
        {
            var hint = EmptyState.Small(Tr("복사한 결과가 여기에 남습니다", "Copied results stay here"));
            hint.Margin = new Thickness(8, 10, 8, 0);
            history.Children.Add(hint);
            return;
        }
        var rows = new RuledRows(10);
        foreach (var line in Lines)
        {
            string expr = line.Expr, value = line.Value;
            var row = ToolUi.Row(ToolLine.Make(null, ToolLine.Words(ToolLine.Name(value), expr), Theme.Glyph(G.Copy, 13, Theme.P.TextFaint)),
                () => Say(Launch.Copied(Launch.Copy(line.Copy), Tr($"복사 완료, {value}", $"Copied, {value}"))), $"{expr}, {value}");
            row.ToolTip = Tr("눌러서 복사", "Click to copy");
            rows.Children.Add(row);
        }
        history.Children.Add(rows);
    }

    /// QA: the line as typed so far.
    public void TypeForQa(string text) => input.Text = text;

    /// QA: a key of the tool's own, as pressed.
    public void PressForQa(string key)
    {
        foreach (UIElement el in keys.Children)
            if (AutomationProperties.GetName(el) == key && el is SmoothBorder { PressLook: { } press }) press.Click?.Invoke();
    }

    public string TextForQa => input.Text;

    /// The keyboard goes back to the line when the key that had it is no longer there.
    private void Focus()
    {
        if (view.IsKeyboardFocusWithin || Edits.IsKeyboardFocusWithin) input.Focus();
    }

    /// Goes on with a sum begun elsewhere (the launcher's own calculator).
    public void Take(string begun)
    {
        input.Text = begun;
        input.CaretIndex = begun.Length;
    }

    public void FocusFirst() => input.Dispatcher.BeginInvoke(() =>
    {
        input.Focus();
        Keyboard.Focus(input);
    }, DispatcherPriority.Input);

    private void Dress() => answer.FontWeight = StyleForm.Now.Words.Figure;

    public void Closed()
    {
        UiStyle.Changed -= Dress;
        CalcHistory.Changed -= Fill;
        input.TextChanged -= Typed;
    }
}
