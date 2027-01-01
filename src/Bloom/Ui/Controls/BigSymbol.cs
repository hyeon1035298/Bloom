using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Bloom.Ui;

/// The chosen emoji or symbol filling the emoji view's preview: an emoji in its colours, first from the grid's small
/// picture (there at once) and sharp as soon as it is drawn at this size; a text symbol in the UI font. It shrinks with a
/// box too small for it.
internal sealed class BigSymbol : Viewbox
{
    /// The square an emoji is drawn in: its face takes ColorEmoji.FaceShare of it, 208.
    private const double Side = 267, SymbolText = 176, Edge = 20;

    public BigSymbol(string text, bool emoji)
    {
        Stretch = Stretch.Uniform;
        StretchDirection = StretchDirection.DownOnly;
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
        Margin = new Thickness(Edge);
        if (!emoji || ColorEmoji.Broken)
        {
            Child = new TextBlock { Text = text, FontFamily = emoji ? Icons.EmojiFont : Theme.Sans, FontSize = SymbolText, Foreground = Theme.P.Text };
            return;
        }
        var picture = new Image { Width = Side, Height = Side, Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
        Child = picture;
        bool dark = Theme.P.Dark;
        if (ColorEmoji.TryCached(text, SymbolCell.PicturePixels(this), dark, out var small)) picture.Source = small;
        Icons.RequestEmoji(text, Pixels(this, Side), dark, large =>
        {
            if (large is not null) picture.Source = large;
        });
    }

    /// The device pixels `size` takes where `on` is shown (more in a QA picture drawn larger than the screen).
    internal static int Pixels(Visual on, double size) =>
        (int)Math.Ceiling(size * VisualTreeHelper.GetDpi(on).DpiScaleX * Theme.Scale * Shots.Scale);
}
