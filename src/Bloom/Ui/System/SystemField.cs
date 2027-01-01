using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Clip;

namespace Bloom.Ui;

/// Where the password of a network or the PIN of a device is typed, on the plane of its opened row. A password is hidden
/// until the eye at its end is pressed.
internal sealed class SystemField : SmoothBorder
{
    private const char Eye = '\uE7B3';

    private const double High = 34, In = 12, EyeWide = 28, EyeSize = 15, EyeIn = 3, TextSize = 15;

    /// What a text box keeps free before its text.
    private const double BoxIn = 2;

    /// As long as a network's password can be.
    private const int Longest = 64;

    private readonly TextBox open = new() { CaretBrush = Theme.P.Accent, SelectionBrush = Theme.P.Selection, SelectionOpacity = 1, MaxLength = Longest };
    private readonly PasswordBox? hidden;
    private readonly TextBlock hint;

    /// Enter in it.
    public event Action? Entered;

    /// `wants`: what is to be typed, as the hint while it is empty and as its name. `secret`: a password.
    public SystemField(string wants, bool secret)
    {
        (Height, Background, Cursor) = (High, Theme.P.SegWellOn, Cursors.IBeam);
        Role = () => Radii.Control(High);
        Padding = new Thickness(In - BoxIn, 0, secret ? EyeIn : In - BoxIn, 0);
        hint = Theme.T(wants, TextSize, Theme.P.TextFaint);
        (hint.Margin, hint.IsHitTestVisible) = (new Thickness(BoxIn, 0, BoxIn, 0), false);
        var typed = new Grid { Children = { hint, Dressed(open, wants) } };
        ClipMarks.Protect(open);
        InputMethod.SetIsInputMethodEnabled(open, false); // the letters on the keys, as a password box has them
        open.TextChanged += (_, _) => Hint();
        if (secret)
        {
            hidden = Dressed(new PasswordBox { CaretBrush = Theme.P.Accent, SelectionBrush = Theme.P.Selection, SelectionOpacity = 1, MaxLength = Longest, PasswordChar = '•' }, wants);
            hidden.PasswordChanged += (_, _) => Hint();
            open.Visibility = Visibility.Collapsed;
            typed.Children.Add(hidden);
            var eye = EyeKey();
            DockPanel.SetDock(eye, Dock.Right);
            Child = new DockPanel { Children = { eye, typed } };
        }
        else Child = typed;
        // a press beside the text is one on it
        MouseLeftButtonDown += (_, e) =>
        {
            Box.Focus();
            e.Handled = true;
        };
        KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            if (!e.IsRepeat) Entered?.Invoke();
        };
    }

    public string Typed => Shows ? open.Text : hidden!.Password;

    /// What is typed can be read.
    private bool Shows => open.Visibility == Visibility.Visible;

    private Control Box => Shows ? open : hidden!;

    private void Hint() => hint.Visibility = Typed.Length == 0 ? Visibility.Visible : Visibility.Hidden;

    private static T Dressed<T>(T box, string name) where T : Control
    {
        (box.FontFamily, box.FontSize, box.Foreground) = (Theme.Sans, TextSize, Theme.P.Text);
        (box.Background, box.BorderThickness, box.Padding) = (Brushes.Transparent, default, default);
        (box.Template, box.VerticalAlignment, box.FocusVisualStyle) = (Launcher.Bare(typeof(T)), VerticalAlignment.Center, null);
        AutomationProperties.SetName(box, name);
        AutomationProperties.SetAutomationId(box, SystemPages.Field);
        box.GotKeyboardFocus += (_, _) =>
        {
            if (Mouse.LeftButton == MouseButtonState.Pressed) return; // the caret goes where it is pressed
            (box as TextBox)?.SelectAll(); // else what is there is to be typed anew
            (box as PasswordBox)?.SelectAll();
        };
        return box;
    }

    private InvokeBorder EyeKey()
    {
        var glyph = Theme.Glyph(Eye, EyeSize, Theme.P.TextDim);
        InvokeBorder eye = null!;
        void Say()
        {
            glyph.Foreground = Shows ? Theme.P.Text : Theme.P.TextDim;
            eye.ToolTip = Shows ? Tr("비밀번호 숨기기", "Hide password") : Tr("비밀번호 보기", "Show password");
        }
        eye = new InvokeBorder(() =>
        {
            Turn();
            Say();
        })
        { Child = glyph, Width = EyeWide, Height = EyeWide, Role = () => Radii.Control(EyeWide), VerticalAlignment = VerticalAlignment.Center };
        Say();
        eye.TakePointer(plane: true);
        eye.TakeKeyboard();
        return eye;
    }

    /// Shows what is typed, or hides it again. The keyboard stays in it, after the last letter.
    private void Turn()
    {
        bool had = Box.IsKeyboardFocusWithin;
        if (Shows) hidden!.Password = open.Text;
        else open.Text = hidden!.Password;
        (open.Visibility, hidden.Visibility) = Shows ? (Visibility.Collapsed, Visibility.Visible) : (Visibility.Visible, Visibility.Collapsed);
        if (!had) return;
        Box.Focus();
        EditingCommands.MoveToLineEnd.Execute(null, Box);
    }
}
