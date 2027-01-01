using System;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// One value typed in on the same surface as ApiKeyWindow (설정 > 미니 플레이어: an address, a user, a program's path, a
/// password): a field — masked when it is a secret, which is never shown, not even while typed — 저장 · 취소 and, when
/// there is a value to take back, 지우기. Enter saves, Esc cancels.
internal sealed class ValueWindow : SheetWindow
{
    private readonly TextBox? text;
    private readonly PasswordBox? secret;
    private readonly TextBlock error;
    private readonly Func<string, string?>? check;
    private string? result;

    private ValueWindow(Window? owner, string title, string about, string value, bool isSecret, bool canClear, Func<string, string?>? check)
        : base(owner, title, about)
    {
        this.check = check;
        if (isSecret)
        {
            secret = new PasswordBox();
            Body.Children.Add(TypedField.Make(secret));
        }
        else
        {
            text = new TextBox { Text = value, FontFamily = Theme.Sans, SelectionBrush = Theme.P.Selection };
            Body.Children.Add(TypedField.Make(text));
        }
        error = Theme.T("", TextSize.Aside, Theme.P.Warn, Theme.Regular, false);
        error.TextWrapping = TextWrapping.Wrap;
        error.Margin = new Thickness(0, 8, 0, 0);
        error.Visibility = Visibility.Collapsed;
        Body.Children.Add(error);
        SaveActions(Save, canClear ? () =>
        {
            result = "";
            Close();
        }
        : null);
        Loaded += (_, _) =>
        {
            if (text is not null)
            {
                text.Focus();
                text.SelectAll();
            }
            else secret!.Focus();
        };
    }

    private void Save()
    {
        string value = (text?.Text ?? secret!.Password).Trim();
        if (check?.Invoke(value) is { } problem)
        {
            error.Text = problem;
            error.Visibility = Visibility.Visible;
            return;
        }
        result = value;
        Close();
    }

    /// QA: the window with a value in it that is not taken, and why.
    internal static ValueWindow WrongForQa(string title, string about, string value, string problem)
    {
        var w = new ValueWindow(null, title, about, value, isSecret: false, canClear: true, _ => problem);
        w.Loaded += (_, _) => w.Save();
        return w;
    }

    /// The typed value (empty: taken back); null when cancelled. `check` returns what is wrong with a value, or null.
    public static string? Ask(Window? owner, string title, string about, string value, bool isSecret, bool canClear, Func<string, string?>? check = null)
    {
        var w = new ValueWindow(owner, title, about, value, isSecret, canClear, check);
        w.ShowDialog();
        return w.result;
    }
}
