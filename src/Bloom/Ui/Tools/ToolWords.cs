using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// The two lines of a tool's list row. `look`: the palette of a ground of its own.
internal static class ToolWords
{
    public static TextBlock Name(string text, bool current = false, Palette? look = null) =>
        TutorialParts.Lines(Theme.T(text, TextSize.Row, (look ?? Theme.P).Text, current ? Theme.Semi : Theme.Regular), 20);

    public static TextBlock Detail(string text, Palette? look = null)
    {
        var line = TutorialParts.Lines(Theme.T(text, TextSize.Aside, (look ?? Theme.P).TextFaint), 18);
        line.Margin = new Thickness(0, 1, 0, 0);
        return line;
    }
}
