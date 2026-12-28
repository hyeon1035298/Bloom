using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Threading;
using Bloom.Search;

namespace Bloom.Ui;

/// 계산기: the answer while you type (units and currency too, as in the search line); Enter copies it and keeps the
/// line below, where a click copies it again; the head's 기록 지우기 clears those lines.
internal sealed class CalcTool : ITool
{
    private readonly Grid view = new();
    private readonly StackPanel history = new() { Margin = new Thickness(8, 2, 8, 8) };
    private readonly TextBox input;
    private readonly TextBlock answer, detail;
    private static IReadOnlyList<CalcAnswer> Lines => CalcHistory.Lines;
    private readonly SmoothBorder clearButton;

    public string Key => "calc";
    public string Name => Tr("계산기", "Calculator");
    public char Glyph => G.Calculator;
    public FrameworkElement View => view;
    public FrameworkElement? Head => clearButton;
    public string? State => null;

    public CalcTool()
    {
        view.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        view.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        view.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var (field, box) = ToolUi.Field(Tr("12*3, 5km to mi, 100 usd", "12*3, 5km to mi, 100 usd"), 15);
        input = box;
        field.Margin = new Thickness(12, 10, 12, 4);
        view.Children.Add(field);
        var result = new StackPanel { Margin = new Thickness(16, 6, 16, 8) };
        answer = Theme.T("", 24, Theme.P.Text, StyleForm.Now.Words.Figure);
        Typography.SetNumeralAlignment(answer, FontNumeralAlignment.Tabular);
        UiStyle.Changed += Dress;
        detail = Theme.T("", 12.5, Theme.P.TextFaint);
        result.Children.Add(answer);
        result.Children.Add(detail);
        Grid.SetRow(result, 1);
        view.Children.Add(result);
        var scroll = ToolUi.Scroll(history);
        Grid.SetRow(scroll, 2);
        view.Children.Add(scroll);
        scroll.SizeChanged += (_, _) => ShowHint();
        void ShowHint()
        {
            if (Lines.Count == 0 && history.Children.Count > 0)
                history.Children[0].Visibility = scroll.ActualHeight >= 32 ? Visibility.Visible : Visibility.Collapsed;
        }
        clearButton = ToolUi.Button(G.Delete, Tr("기록 지우기", "Clear history"), () =>
        {
            CalcHistory.Clear();
            detail.Text = Tr("기록 삭제 완료", "History cleared");
            ShowHint();
        });
        input.TextChanged += (_, _) => Show();
        input.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Enter) return;
            e.Handled = true;
            Keep();
        };
        CalcHistory.Changed += Fill;
        Fill();
    }

    private void Show()
    {
        var a = Evaluate();
        answer.Text = a?.Value ?? "";
        detail.Text = a?.Detail ?? (input.Text.Trim().Length > 0 && a is null ? Tr("식을 계속 입력하세요", "Continue typing expression") : "");
    }

    private CalcAnswer? Evaluate() => Calculator.Evaluate(input.Text) ?? DateCalc.Evaluate(input.Text) ?? WorldClock.Evaluate(input.Text);

    private void Keep()
    {
        if (Evaluate() is not { Copy.Length: > 0 } a) return;
        bool ok = CalcHistory.Copy(a);
        detail.Text = Launch.Copied(ok, Tr("복사 완료", "Copied"));
        input.SelectAll();
    }

    private void Fill()
    {
        history.Children.Clear();
        clearButton.Visibility = Lines.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (Lines.Count == 0)
        {
            var hint = ToolUi.Empty(Tr("복사한 결과가 여기에 남습니다", "Copied results stay here"));
            hint.Margin = new Thickness(8, 4, 8, 0);
            history.Children.Add(hint);
            return;
        }
        foreach (var line in Lines)
        {
            string expr = line.Expr, value = line.Value;
            var g = new StackPanel();
            g.Children.Add(ToolWords.Name(value));
            g.Children.Add(ToolWords.Detail(expr));
            var row = ToolUi.Row(g, () =>
            {
                detail.Text = Launch.Copied(Launch.Copy(line.Copy), Tr($"복사 완료, {value}", $"Copied, {value}"));
                Announcements.Say(detail, detail.Text, "calculator");
            }, $"{expr}, {value}");
            row.ToolTip = Tr("눌러서 복사", "Click to copy");
            history.Children.Add(row);
        }
    }

    /// QA: the line as typed so far.
    public void TypeForQa(string text) => input.Text = text;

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
    }
}
