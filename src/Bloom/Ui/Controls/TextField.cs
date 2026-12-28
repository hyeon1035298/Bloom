using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// A line of free text on a settings row (a model name, a program's path): a box, and 적용 while what is typed is not the
/// kept text (its room stays, so the box never moves). Enter applies, Esc puts the kept text back; the field's Tag answers
/// the keys while it is typed in (like DigitBox's). `Check` returns why a text is not taken (shown beside the field), null
/// when it is; an empty text is always taken (it means "the default").
internal sealed class TextField : StackPanel
{
    private readonly TextBox box;
    private readonly SmoothBorder well;
    private readonly SmoothBorder? apply;
    private readonly TextBlock error = Theme.T("", 12, Theme.P.Danger, Theme.Regular, false);
    private string kept;

    public event Action<string>? Applied;
    public Action? Done;
    public Func<string, string?>? Check;

    /// `button`: 적용 beside the field; without it Enter alone applies (a form with a button of its own).
    public TextField(string? value, string hintText, double width = 230, bool button = true, string? name = null, int lines = 0)
    {
        kept = value ?? "";
        bool form = lines > 0, many = lines > 1;
        Orientation = form ? Orientation.Vertical : Orientation.Horizontal;
        VerticalAlignment = VerticalAlignment.Center;
        box = new TextBox
        {
            Text = kept,
            Width = form ? double.NaN : width,
            FontFamily = Theme.Sans,
            FontSize = form ? TextSize.Row : TextSize.Note,
            FontWeight = Theme.Regular,
            Foreground = Theme.P.Text,
            CaretBrush = Theme.P.Accent,
            SelectionBrush = Theme.P.Selection,
            SelectionOpacity = 1,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            VerticalAlignment = many ? VerticalAlignment.Stretch : VerticalAlignment.Center,
            AcceptsReturn = many,
            TextWrapping = many ? TextWrapping.Wrap : TextWrapping.NoWrap,
            Template = many ? Launcher.ScrollTextBox() : Launcher.BareTextBox(),
        };
        System.Windows.Automation.AutomationProperties.SetName(box, name ?? hintText);
        var hint = Theme.T(hintText, 13, Theme.P.TextFaint, ellipsis: false);
        hint.IsHitTestVisible = false;
        hint.VerticalAlignment = many ? VerticalAlignment.Top : VerticalAlignment.Center;
        if (many) hint.TextWrapping = TextWrapping.Wrap;
        hint.TextTrimming = TextTrimming.CharacterEllipsis;
        var inner = new Grid();
        inner.Children.Add(hint);
        inner.Children.Add(box);
        void ShowHint() => hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        box.TextChanged += (_, _) =>
        {
            ShowHint();
            ShowApply();
            Say(null);
        };
        ShowHint();
        well = new SmoothBorder
        {
            Background = Theme.P.Well,
            Role = () => form ? Radii.Field : Radii.Control(30),
            Padding = form ? new Thickness(10, many ? 7 : 0, 10, many ? 7 : 0) : new Thickness(10, 5, 10, 6),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.IBeam,
            Child = inner,
        };
        well.MouseLeftButtonDown += (_, e) =>
        {
            FocusBox();
            e.Handled = true;
        };
        Children.Add(well);
        if (button)
        {
            apply = ActionButton.Make(Tr("적용", "Apply"), false, Apply);
            ((InvokeBorder)apply).TakeKeyboard();
            apply.Margin = new Thickness(8, 0, 0, 0);
            Children.Add(apply);
            ShowApply();
        }
        error.Margin = form ? new Thickness(0, 5, 0, 0) : new Thickness(10, 0, 0, 0);
        Children.Add(error);
        if (form)
        {
            if (!double.IsNaN(width))
            {
                well.HorizontalAlignment = HorizontalAlignment.Left;
                well.Width = width;
            }
            well.Height = many ? 128 : 34;
            well.BorderThickness = new Thickness(1.5);
            well.ToolTip = hintText;
            error.TextWrapping = TextWrapping.Wrap;
            box.IsKeyboardFocusedChanged += (_, _) => FieldLine();
        }
        Say(null);
        if (form) return; // the editor owns Enter, Esc and validation across its fields
        box.Tag = (Func<Key, bool>)(key =>
        {
            switch (key)
            {
                case Key.Enter:
                    Apply();
                    return true;
                case Key.Escape:
                    box.Text = kept;
                    Done?.Invoke();
                    return true;
                default:
                    return false;
            }
        });
    }

    /// What is typed in now, applied or not (a form whose own button reads it: 설정 > 애드온's 새 폴더).
    public string Text => box.Text.Trim();

    public TextBox Input => box;

    public void FocusBox()
    {
        box.Focus();
        Keyboard.Focus(box);
        if (!box.AcceptsReturn) box.SelectAll();
    }

    private void Apply()
    {
        string text = box.Text.Trim();
        if (text.Length > 0 && Check?.Invoke(text) is { } why)
        {
            Say(why);
            return;
        }
        box.Text = kept = text;
        ShowApply();
        Applied?.Invoke(text);
    }

    private void ShowApply()
    {
        if (apply is null) return;
        bool same = Text == kept;
        if (same && apply.IsKeyboardFocused) FocusBox();
        apply.Visibility = same ? Visibility.Hidden : Visibility.Visible;
    }

    /// What is wrong with what is typed, after the button; null: nothing, and it takes no room.
    private void FieldLine() => well.BorderBrush = error.Visibility == Visibility.Visible ? Theme.P.Danger
        : box.IsKeyboardFocused ? Theme.P.TextDim : Brushes.Transparent;

    public void Say(string? why)
    {
        bool changed = error.Text != (why ?? "");
        error.Text = why ?? "";
        error.Visibility = why is null ? Visibility.Collapsed : Visibility.Visible;
        if (Orientation == Orientation.Vertical)
        {
            FieldLine();
            System.Windows.Automation.AutomationProperties.SetHelpText(box, why ?? "");
        }
        if (changed && why is not null) Announcements.Say(error, why, "field");
    }
}
