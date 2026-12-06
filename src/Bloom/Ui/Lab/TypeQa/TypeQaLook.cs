using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Bloom.Ui;

/// The pieces Type QA's screen is drawn with, in the lab's direction A look: cards on the page, small labels, capsule
/// buttons and chips, a text well. Theme brushes only, so a theme switch repaints them.
internal static class TypeQaLook
{
    public const double CardRadius = 12, Gap = 28, Small = 12, Body = 13;

    /// A card: the faint raised fill with a light line along its top.
    public static SmoothBorder Card(UIElement child, Thickness padding) => new()
    {
        Child = child,
        Background = Theme.P.Card,
        TopLine = Theme.P.Hilite,
        CornerRadius = Radii.Card(CardRadius),
        Padding = padding,
    };

    /// A small dim label above a control.
    public static TextBlock Label(string text) => Theme.T(text, Small, Theme.P.TextDim, Theme.Medium, false);

    /// Running text that wraps (a question, a report line).
    public static TextBlock Text(string text, double size, Brush color, FontWeight? weight = null)
    {
        var t = Theme.T(text, size, color, weight, false);
        t.TextWrapping = TextWrapping.Wrap;
        t.VerticalAlignment = VerticalAlignment.Top;
        return t;
    }

    /// A plain capsule button.
    public static SmoothBorder Button(string label, Action click, double height = 30)
    {
        var b = new SmoothBorder
        {
            Child = Theme.Label(label, 12.5, Theme.P.Text, Theme.Medium, inBorder: true),
            CornerRadius = Radii.Control(height / 2, height),
            Height = height,
            Padding = new Thickness(14, 0, 14, 0),
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
        };
        ButtonLook.Apply(b);
        b.MouseLeftButtonUp += (_, e) =>
        {
            click();
            e.Handled = true;
        };
        return b;
    }

    /// The window's primary step in the accent (시작); dimmed and inert while `enabled` is false.
    public static SmoothBorder Primary(string label, Action click)
    {
        var b = ActionButton.Make(label, true, click);
        b.Margin = new Thickness(0);
        b.Height = 32;
        b.Padding = new Thickness(20, 0, 20, 0);
        b.IsEnabledChanged += (_, _) =>
        {
            b.Opacity = b.IsEnabled ? 1 : 0.45;
            b.Cursor = b.IsEnabled ? Cursors.Hand : Cursors.Arrow;
        };
        return b;
    }

    /// A round dot of a state colour.
    public static Ellipse Dot(Brush fill, double size = 8) => new() { Width = size, Height = size, Fill = fill, VerticalAlignment = VerticalAlignment.Center };

    /// The colour a verdict is marked with: 수정 the warning colour, 통과 the working one, the rest faint.
    public static Brush VerdictBrush(string verdict) => verdict switch
    {
        TypeQaVerdict.Fix => Theme.P.Warn,
        TypeQaVerdict.Pass => Theme.P.Ok,
        _ => Theme.P.TextFaint,
    };

    /// A verdict tag: the verdict's words on a small capsule.
    public static SmoothBorder Tag(string verdict) => new()
    {
        Child = Theme.Label(TypeQaVerdict.Name(verdict), 11.5, verdict == TypeQaVerdict.Fix ? Theme.P.Warn : Theme.P.TextDim, Theme.Medium, inBorder: true),
        Background = Theme.P.Card,
        CornerRadius = Radii.Control(6, 22),
        Height = 22,
        Padding = new Thickness(8, 0, 8, 0),
        VerticalAlignment = VerticalAlignment.Center,
    };

    /// A text well with a hint shown while it is empty; `lines` > 1 makes it a multi-line box.
    public static (Border well, TextBox box) Field(string text, string hint, int lines = 1)
    {
        var box = new TextBox
        {
            Text = text,
            FontFamily = Theme.Sans,
            FontSize = Body,
            Foreground = Theme.P.Text,
            CaretBrush = Theme.P.Accent,
            SelectionBrush = Theme.P.Selection,
            SelectionOpacity = 1,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            AcceptsReturn = lines > 1,
            TextWrapping = lines > 1 ? TextWrapping.Wrap : TextWrapping.NoWrap,
            MinHeight = lines * 19,
            VerticalContentAlignment = VerticalAlignment.Top,
            Template = Launcher.BareTextBox(),
        };
        var hintText = Theme.T(hint, Body, Theme.P.TextFaint, Theme.Regular, true);
        hintText.IsHitTestVisible = false;
        hintText.VerticalAlignment = VerticalAlignment.Top;
        void ShowHint() => hintText.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        box.TextChanged += (_, _) => ShowHint();
        ShowHint();
        var inner = new Grid();
        inner.Children.Add(hintText);
        inner.Children.Add(box);
        var well = new SmoothBorder
        {
            Background = Theme.P.Well,
            CornerRadius = Radii.Control(8),
            Padding = new Thickness(12, 8, 12, 9),
            Cursor = Cursors.IBeam,
            Child = inner,
        };
        well.MouseLeftButtonDown += (_, e) =>
        {
            box.Focus();
            Keyboard.Focus(box);
            e.Handled = true;
        };
        return (well, box);
    }
}
