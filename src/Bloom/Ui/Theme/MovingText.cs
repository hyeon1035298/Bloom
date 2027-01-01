using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui;

/// Live glyphs snap to whole pixels and can keep resnapping after a glide. Move the words as pictures
/// at device resolution, not the entire page: resampling a screen of empty space costs more than
/// drawing the cards and rules live. Bound the walk as well as the pictures on long lists.
/// A redirected glide keeps the pictures it still shows: drawing them again on every wheel notch
/// costs the software renderer whole frames.
internal sealed class MovingText
{
    private const int MaxPicturePixels = 1024 * 1024, MaxNodes = 2048;
    private const double DipsPerInch = 96;
    private readonly List<TextBlock> words = [];
    private readonly BitmapCache picture;

    private MovingText(double scale)
    {
        picture = new BitmapCache(scale);
        picture.Freeze();
    }

    public static MovingText? Capture(FrameworkElement view, Rect viewport, double scale)
    {
        // WPF scales a BitmapCache by the primary display's DPI, not the window's.
        uint systemDpi = GetDpiForSystem();
        if (systemDpi == 0) return null;
        var cache = new MovingText(scale * DipsPerInch / systemDpi);
        return cache.Follow(view, viewport, scale) ? cache : null;
    }

    /// Let go of the words outside `viewport` (in the view's coordinates) and take the ones new to it.
    /// Those still inside keep their picture and come first in the pixel limit. False: no words are held.
    public bool Follow(FrameworkElement view, Rect viewport, double scale)
    {
        int left = MaxNodes;
        double pixels = MaxPicturePixels;
        words.RemoveAll(text =>
        {
            if (text.CacheMode != picture) return true; // the view has given it another one
            if (text.IsVisible && view.IsAncestorOf(text)
                && Take(text, text.TransformToAncestor(view).TransformBounds(new Rect(text.RenderSize)))) return false;
            text.ClearValue(UIElement.CacheModeProperty);
            return true;
        });
        Visit(view, Matrix.Identity);
        return words.Count > 0;

        bool Take(TextBlock text, Rect box)
        {
            double area = Math.Ceiling(text.RenderSize.Width * scale) * Math.Ceiling(text.RenderSize.Height * scale);
            if (area <= 0 || area > pixels || !viewport.IntersectsWith(box)) return false;
            pixels -= area;
            return true;
        }

        // `place` takes the node's own coordinates to the view's.
        void Visit(DependencyObject node, Matrix place)
        {
            left--;
            if (node is UIElement { IsVisible: false } or UIElement { CacheMode: not null }) return;
            if (node is UIElement { RenderSize: { Width: > 0, Height: > 0 } size })
            {
                var box = Rect.Transform(new Rect(size), place);
                if (node is TextBlock text)
                {
                    if (text.ReadLocalValue(UIElement.CacheModeProperty) != DependencyProperty.UnsetValue || !Take(text, box)) return;
                    words.Add(text);
                    text.CacheMode = picture;
                    return;
                }
                // Without this a long page spends the whole walk on the parts above the viewport.
                if (!viewport.IntersectsWith(box)) return;
            }
            int count = VisualTreeHelper.GetChildrenCount(node);
            for (int i = 0; i < count && left > 0 && pixels > 0; i++)
            {
                var child = VisualTreeHelper.GetChild(node, i);
                if (child is not Visual visual) continue;
                var at = VisualTreeHelper.GetTransform(visual)?.Value ?? Matrix.Identity;
                var offset = VisualTreeHelper.GetOffset(visual);
                at.Translate(offset.X, offset.Y);
                at.Append(place);
                Visit(child, at);
            }
        }
    }

    public void Clear()
    {
        foreach (var text in words)
            if (text.CacheMode == picture) text.ClearValue(UIElement.CacheModeProperty);
        words.Clear();
    }

    [DllImport("user32.dll")] private static extern uint GetDpiForSystem();
}
