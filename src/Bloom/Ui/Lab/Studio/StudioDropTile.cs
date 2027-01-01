using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui;

/// The place for one more file on a canvas that has one already (the second of two versions), as large as the artboard
/// it stands for: a dashed box that lights while a file it takes is over it; a press picks one.
internal sealed class StudioDropTile : StudioButton
{
    public StudioDropTile(char glyph, string title, Func<IReadOnlyList<string>, bool> fits, Func<IReadOnlyList<string>, bool> take, Action pick)
    {
        Role = () => Radii.Card;
        Background = Brushes.Transparent;
        var plate = new Grid();
        Child = plate;
        plate.Children.Add(new StudioDashes());
        var col = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12) };
        var mark = Theme.Glyph(glyph, 20, Theme.P.TextDim);
        mark.HorizontalAlignment = HorizontalAlignment.Center;
        col.Children.Add(mark);
        var words = Theme.T(Core.Hangul.KeepAll(title), 14, Theme.P.Text, Theme.Semi, false);
        words.TextWrapping = TextWrapping.Wrap;
        words.TextAlignment = TextAlignment.Center;
        words.Margin = new Thickness(0, 10, 0, 0);
        col.Children.Add(words);
        plate.Children.Add(col);
        MouseEnter += (_, _) => Background = Theme.P.Hover;
        MouseLeave += (_, _) => Background = Brushes.Transparent;
        LabDrop.Wire(this, fits, take, lit => Background = lit ? Theme.P.Hover : Brushes.Transparent);
        Bind(pick, title);
    }
}
