using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// A value in the right column on its own well: a faint label ("X"), the value, and words at its end. With `apply` it is
/// typed into: Enter or leaving the field hands the text over (false: it was not a value, and the old one comes back),
/// Esc puts the old one back.
internal sealed class StudioField : SmoothBorder
{
    public const double Tall = ActionButton.StepHeight;

    private readonly TextBox? box;
    private readonly TextBlock? words;
    private readonly Func<string, bool>? apply;
    private string kept;
    private bool warned;

    public StudioField(string? label, string value, Func<string, bool>? apply = null, FrameworkElement? tail = null, FrameworkElement? lead = null, string? name = null)
    {
        this.apply = apply;
        kept = value;
        Height = Tall;
        Role = () => Radii.Field;
        Background = Theme.P.SegWell;
        BorderThickness = new Thickness(1);
        BorderBrush = Brushes.Transparent;
        Look = Pad;
        var row = new DockPanel();
        if (lead is not null)
        {
            lead.Margin = new Thickness(0, 0, 9, 0);
            row.Children.Add(lead);
        }
        if (label is not null)
        {
            var caption = Theme.T(label, 12.5, Theme.P.TextOnFrame, Theme.Regular, false);
            caption.Margin = new Thickness(0, 0, 9, 0);
            row.Children.Add(caption);
        }
        if (tail is not null)
        {
            tail.VerticalAlignment = VerticalAlignment.Center;
            tail.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(tail, Dock.Right);
            row.Children.Add(tail);
        }
        if (apply is null)
        {
            words = Theme.T(value, ActionButton.StepSize, Theme.P.Text, Theme.Medium);
            row.Children.Add(words);
        }
        else
        {
            box = Bare(value, ActionButton.StepSize, name: name ?? label);
            box.LostKeyboardFocus += (_, _) => Take();
            box.PreviewKeyDown += (_, e) =>
            {
                if (e.Key is not (Key.Enter or Key.Escape)) return;
                if (e.Key == Key.Escape) box.Text = kept;
                Take();
                box.SelectAll();
                e.Handled = true;
            };
            box.GotKeyboardFocus += (_, _) => BorderBrush = Theme.P.EdgeStrong;
            Cursor = Cursors.IBeam;
            MouseLeftButtonDown += (_, e) =>
            {
                if (box.IsKeyboardFocusWithin) return;
                box.Focus();
                box.SelectAll();
                e.Handled = true;
            };
            row.Children.Add(box);
        }
        Child = row;
    }

    /// The room at a field's two ends.
    internal static void Pad(SmoothBorder field) => field.Padding = new Thickness(9, 0, 9, 0);

    /// The value shown, unless it is being typed in.
    public string Value
    {
        get => kept;
        set
        {
            kept = value;
            if (words is not null) words.Text = value;
            if (box is { IsKeyboardFocused: false }) box.Text = value;
            Follows?.Invoke(value);
        }
    }

    /// What stands beside the value and goes with it (a colour's swatch).
    public Action<string>? Follows { get; init; }

    /// Ringed in the warning colour: a value that is to be put right.
    public bool Warned
    {
        get => warned;
        set
        {
            warned = value;
            if (box?.IsKeyboardFocused != true) BorderBrush = Ring;
        }
    }

    private Brush Ring => warned ? Theme.P.Warn : Brushes.Transparent;

    /// What was typed is handed over, as when the field is left.
    public void Take()
    {
        if (box is null) return;
        BorderBrush = Ring;
        string text = box.Text.Trim();
        if (text == kept) return;
        if (text.Length > 0 && apply!(text)) kept = text;
        else box.Text = kept;
    }

    /// A text box with no look of its own.
    internal static TextBox Bare(string text, double size, bool lines = false, string? name = null)
    {
        var box = new TextBox
        {
            Text = text,
            FontFamily = Theme.Sans,
            FontSize = size,
            FontWeight = lines ? Theme.Regular : Theme.Medium,
            Foreground = Theme.P.Text,
            CaretBrush = Theme.P.Text,
            SelectionBrush = Theme.P.Selection,
            SelectionOpacity = 1,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            VerticalAlignment = lines ? VerticalAlignment.Stretch : VerticalAlignment.Center,
            AcceptsReturn = lines,
            TextWrapping = lines ? TextWrapping.Wrap : TextWrapping.NoWrap,
            VerticalScrollBarVisibility = lines ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
            Template = Launcher.BareTextBox(),
        };
        if (name is not null) AutomationProperties.SetName(box, name);
        return box;
    }
}
