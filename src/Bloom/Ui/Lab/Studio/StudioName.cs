using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Bloom.Ui;

/// A job's name that can be changed where it stands (the top line, the rail, a card of 모두 보기): Enter or leaving the
/// field keeps the new one, Esc or an empty name leaves it.
internal sealed class StudioName : ContentControl
{
    private const int MaxLength = 120;

    private readonly TextBlock words;
    private readonly double size;
    private readonly TextAlignment align;

    public StudioName(TextBlock words, TextAlignment align = TextAlignment.Left)
    {
        this.words = words;
        this.align = align;
        size = words.FontSize;
        Focusable = false;
        Content = words;
        VerticalAlignment = VerticalAlignment.Center;
    }

    public TextBlock Words => words;

    /// Whether a name is being typed here.
    public bool Editing => Content != words;

    public void Edit(string name, Action<string> keep)
    {
        if (Editing) return;
        var box = StudioField.Bare(name, size, name: Tr("이름 바꾸기", "Rename"));
        box.MaxLength = MaxLength;
        box.TextAlignment = align;
        bool done = false;
        void End(bool take)
        {
            if (done) return;
            done = true;
            Content = words;
            string text = box.Text.Trim();
            if (take && text.Length > 0 && text != name) keep(text);
        }
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Escape)) return;
            End(e.Key == Key.Enter);
            e.Handled = true;
        };
        box.LostKeyboardFocus += (_, _) => End(true);
        var field = new SmoothBorder { Background = Theme.P.SegWell, BorderBrush = Theme.P.EdgeStrong, BorderThickness = new Thickness(1), CornerRadius = Radii.Control(24), Padding = new Thickness(5, 1, 5, 2), Margin = new Thickness(-6, 0, -6, 0), MinWidth = align == TextAlignment.Left ? 180 : 0, Child = box };
        OutsidePress.Closes(field, () => End(true), OutsideClick.GoesFirst); // most of what is clicked takes no focus
        Content = field;
        Dispatcher.BeginInvoke(() =>
        {
            box.Focus();
            box.SelectAll();
        }, DispatcherPriority.Loaded);
    }
}
