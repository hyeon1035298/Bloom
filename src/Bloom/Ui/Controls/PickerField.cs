using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Search;

namespace Bloom.Ui;

/// The search field at the top of a picker: a lens and the text, sunk into the card (PickerSpace.Field). It has the
/// keyboard while the picker is open. A digit typed while it is empty may stand for a row (Digit).
internal sealed class PickerField : SmoothBorder
{
    /// From the field's edge to its lens, and from the lens to the text.
    private const double Inset = 11, LensGap = 10;

    private readonly TextBox box = new();
    private readonly TextBlock hint;

    /// The text changed.
    public Action? Changed;

    /// 1 to 9 typed into the empty field: true when a row took it, false to have it typed.
    public Func<int, bool>? Digit;

    public PickerField(string about)
    {
        Height = PickerSpace.Head;
        Role = () => Radii.Control(PickerSpace.Head);
        Background = PickerSpace.Field;
        Padding = new Thickness(Inset, 0, Inset, 0);
        Cursor = Cursors.IBeam;

        box.Template = Launcher.BareTextBox();
        box.BorderThickness = new Thickness(0);
        box.Background = Brushes.Transparent;
        box.CaretBrush = Theme.P.Accent;
        box.Foreground = Theme.P.Text;
        box.SelectionBrush = Theme.P.Selection;
        box.VerticalContentAlignment = VerticalAlignment.Center;
        box.FontFamily = Theme.Sans;
        box.FontSize = PickerSpace.Words;
        AutomationProperties.SetName(box, about);
        hint = Theme.T(about, PickerSpace.Words, Theme.P.TextFaint);
        hint.VerticalAlignment = VerticalAlignment.Center;
        hint.IsHitTestVisible = false;
        box.TextChanged += (_, _) =>
        {
            hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            Changed?.Invoke();
        };
        // before the text goes in, so that it works the same with a Korean keyboard
        box.PreviewTextInput += (_, e) =>
        {
            if (box.Text.Length == 0 && e.Text is [>= '1' and <= '9'] && Digit?.Invoke(e.Text[0] - '0') == true) e.Handled = true;
        };
        MouseLeftButtonDown += (_, _) => Focus();

        var line = new DockPanel();
        var lens = Theme.Glyph(G.Search, 13, Theme.P.TextDim);
        lens.Margin = new Thickness(0, 0, LensGap, 0);
        lens.VerticalAlignment = VerticalAlignment.Center;
        line.Children.Add(lens);
        var words = new Grid();
        words.Children.Add(hint);
        words.Children.Add(box);
        line.Children.Add(words);
        Child = line;
    }

    /// The box the keyboard goes to.
    public UIElement Input => box;

    public string Text => box.Text.Trim();

    public void Clear() => box.Clear();

    /// The keyboard back in the field.
    public new void Focus() => Keyboard.Focus(box);
}
