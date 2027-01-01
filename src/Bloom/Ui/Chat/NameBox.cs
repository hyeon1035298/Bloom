using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Bloom.Ui;

/// A name being changed where it stands on its row (a group's, a T3 thread's): Enter or a click elsewhere keeps it, Esc
/// leaves it as it was. The cursor is in it, the name selected, as soon as it shows.
internal sealed class NameBox : SmoothBorder
{
    /// Within a row of the side (SideSpace.Row).
    private const double Tall = 26;

    private bool done;

    /// `ended` is called once: whether to keep what was typed, and what that is.
    public NameBox(string name, int most, Action<bool, string> ended)
    {
        Box = new TextBox
        {
            Text = name,
            FontFamily = Theme.Sans,
            FontSize = SideSpace.Words,
            Foreground = Theme.P.Text,
            CaretBrush = Theme.P.Accent,
            SelectionBrush = Theme.P.Selection,
            SelectionOpacity = 1,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(0),
            MaxLength = most,
            Template = Launcher.BareTextBox(),
        };
        Box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Escape)) return;
            End(e.Key == Key.Enter);
            e.Handled = true;
        };
        Box.LostKeyboardFocus += (_, _) => End(true);
        OutsidePress.Closes(this, () => End(true), OutsideClick.GoesFirst); // most of what is clicked takes no focus
        Dispatcher.BeginInvoke(() =>
        {
            Box.Focus();
            Box.SelectAll();
        }, DispatcherPriority.Loaded);
        Child = Box;
        Background = Theme.P.Well;
        Height = Tall;
        Role = () => Radii.Control(Tall);
        Padding = new Thickness(5, 0, 7, 0);
        Margin = new Thickness(-5, 0, 0, 0); // the name stays where it was
        VerticalAlignment = VerticalAlignment.Center;

        void End(bool keep)
        {
            if (done) return;
            done = true;
            ended(keep, Box.Text);
        }
    }

    public TextBox Box { get; }
}
