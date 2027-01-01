using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// A few lines of text typed into in the right column (a layer's prompt, an example prompt), or one line of it
/// (`lines` false): faint words while it is empty, and the text handed over when the field is left.
internal sealed class StudioText : SmoothBorder
{
    /// The height of a field of one line.
    public const double OneLine = ActionButton.StepHeight;

    private readonly TextBox box;
    private readonly Action<string> changed;
    private string kept;

    /// Every change while it is typed into.
    public event Action? Typed;

    /// Enter in a field of one line.
    public event Action? Entered;

    public StudioText(string text, string hint, double least, double most, Action<string> changed, bool lines = true, string? name = null)
    {
        kept = text;
        Padding = lines ? new Thickness(11, 9, 11, 10) : new Thickness(11, 7, 11, 8);
        MinHeight = least;
        MaxHeight = most;
        Cursor = Cursors.IBeam;
        double size = lines ? 13 : ActionButton.StepSize;
        box = StudioField.Bare(text, size, lines: true, name: name ?? hint);
        if (lines)
        {
            Radii.Fit(this);
            Background = Theme.P.SegWell;
        }
        else FieldPlate.Of(this, box);
        box.AcceptsReturn = lines;
        TextBlock.SetLineHeight(box, 20);
        var empty = Theme.T(Core.Hangul.KeepAll(hint), size, Theme.P.TextOnFrame, Theme.Regular, false);
        empty.TextWrapping = TextWrapping.Wrap;
        empty.LineHeight = 20;
        empty.VerticalAlignment = VerticalAlignment.Top;
        empty.IsHitTestVisible = false;
        void Hint() => empty.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Hint();
        var both = new Grid();
        both.Children.Add(empty);
        both.Children.Add(box);
        Child = both;
        box.TextChanged += (_, _) =>
        {
            Hint();
            Typed?.Invoke();
        };
        this.changed = changed;
        box.LostKeyboardFocus += (_, _) => Take();
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && !lines) Entered?.Invoke();
            else if (e.Key == Key.Escape && box.Text != kept) box.Text = kept;
            else return;
            e.Handled = true;
        };
        MouseLeftButtonDown += (_, e) =>
        {
            if (box.IsKeyboardFocusWithin) return;
            box.Focus();
            box.CaretIndex = box.Text.Length;
            e.Handled = true;
        };
    }

    public string Text => box.Text.Trim();

    /// What was typed is handed over, as when the field is left.
    public void Take()
    {
        if (box.Text == kept) return;
        kept = box.Text;
        changed(kept.Trim());
    }

    /// Other words in its place, unless it is being typed in.
    public void Show(string text)
    {
        if (box.IsKeyboardFocused || text == box.Text) return;
        kept = text;
        box.Text = text;
    }
}
