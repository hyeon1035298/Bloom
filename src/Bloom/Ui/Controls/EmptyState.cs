using System;
using System.Windows;
using System.Windows.Controls;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// A list with nothing to choose. Only the next steps are buttons, not the explanation.
internal sealed class EmptyState : StackPanel
{
    public EmptyState(Search.EmptyWords words, Action<ActionItem> run)
    {
        HorizontalAlignment = HorizontalAlignment.Center;
        var tile = words.Working ? Icons.OnTile(new WorkRing(20, 2, Theme.P.TextDim), Icons.HeadTile)
            : Icons.OnTile(IconSpec.Of(words.Glyph), Icons.HeadTile);
        tile.HorizontalAlignment = HorizontalAlignment.Center;
        Children.Add(tile);
        var title = Theme.T(words.Title, TextSize.Title, Theme.P.Text, Theme.Semi);
        title.TextAlignment = TextAlignment.Center;
        title.Margin = new Thickness(0, 16, 0, 0);
        Children.Add(title);
        if (words.Reason is { Length: > 0 } reason)
        {
            var note = Theme.T(Hangul.KeepAll(reason), TextSize.Note, Theme.P.TextDim, ellipsis: false);
            note.TextWrapping = TextWrapping.Wrap;
            note.TextAlignment = TextAlignment.Center;
            note.MaxWidth = 420;
            note.Margin = new Thickness(0, 6, 0, 0);
            Children.Add(note);
        }
        if (words.Steps.Length == 0) return;
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(-4, 8, -4, 0) };
        foreach (var step in words.Steps)
        {
            var button = ActionButton.Quiet(step.Title, buttons.Children.Count == 0 ? "Enter" : step.Keys, () => run(step));
            button.Margin = new Thickness(4, 8, 4, 0);
            buttons.Children.Add(button);
        }
        Children.Add(buttons);
    }

    /// In a narrow pane: without the picture, what is missing over what to do about it. `look`: the pane's own colours.
    public static StackPanel Small(string title, string? next = null, Palette? look = null)
    {
        var p = look ?? Theme.P;
        TextBlock Words(string text, double size, System.Windows.Media.Brush ink)
        {
            var words = Theme.T(Hangul.KeepAll(text), size, ink, Theme.Regular, false);
            words.TextWrapping = TextWrapping.Wrap;
            words.TextAlignment = TextAlignment.Center;
            return words;
        }
        var box = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(16, 24, 16, 0) };
        box.Children.Add(Words(title, TextSize.Note, p.TextDim));
        if (next is null) return box;
        var note = Words(next, TextSize.Small, p.TextFaint);
        note.Margin = new Thickness(0, 4, 0, 0);
        box.Children.Add(note);
        return box;
    }

    /// Beside real results the empty section keeps its own place, without a selection or a shortcut.
    public static FrameworkElement Line(Search.EmptyWords words, Action<ActionItem> run)
    {
        var text = Theme.T(words.Title, TextSize.Note, Theme.P.TextDim);
        text.VerticalAlignment = VerticalAlignment.Center;
        var line = new DockPanel { Height = Row.ListHeight, Margin = new Thickness(LauncherSpace.Side, 0, LauncherSpace.Side, 0) };
        // Kept clips or palettes still leave a way to turn history on or pick a region.
        foreach (var step in words.Steps)
        {
            var button = ActionButton.Quiet(step.Title, null, () => run(step));
            DockPanel.SetDock(button, Dock.Right);
            line.Children.Add(button);
        }
        line.Children.Add(text);
        return line;
    }
}
