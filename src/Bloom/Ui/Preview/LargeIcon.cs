using System.Windows;
using System.Windows.Controls;
using Bloom.Search;

namespace Bloom.Ui;

/// An icon larger than a row's, on no tile. A row keeps a small picture of a program's: that one stands in until the
/// shell gives a sharp one, which is kept no longer than it shows.
internal static class LargeIcon
{
    /// The pixels asked of the shell, enough for the largest of these (88) on a screen at 250 %.
    private const int ShellPixels = 256;

    public static FrameworkElement Of(IconSpec icon, double size)
    {
        var box = Icons.Build(icon, size);
        if (icon.ShellPath is { } path && box is Border { Child: Image image })
            Icons.Large(path, ShellPixels, iconOnly: true, source => image.Source = source ?? image.Source);
        return box;
    }
}
