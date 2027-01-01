using System.Windows;
using Bloom.App;
using Bloom.Ocr;

namespace Bloom.Ui;

/// The view submitted to WPF, in both native pixels and the units used to lay out the page.
/// Only the home needs a draw number: e.g. a stream in a chat must not hold back its window.
internal readonly record struct LauncherFrame(ScreenRect Bounds, double Dpi, double Scale, int ThemeRevision,
    bool Acrylic, (int Glass, int? Cards) Transparency, Mode View, Size Body, int? HomeDraw, double Top, Size? Sheet, bool Arranged)
{
    internal bool Matches(LauncherFrame now) =>
        Arranged && !Bounds.IsEmpty && Body.Width > 0 && Body.Height > 0 &&
        (Sheet is null || Sheet == Body) && this == now;
}
