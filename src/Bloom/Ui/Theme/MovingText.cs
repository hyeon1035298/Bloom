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
        MovingText? cache = null;
        int left = MaxNodes;
        double pixels = MaxPicturePixels;
        Visit(view);
        return cache;

        void Visit(DependencyObject node)
        {
            left--;
            if (node is UIElement { IsVisible: false } or UIElement { CacheMode: not null }) return;
            if (node is TextBlock text)
            {
                if (text.ReadLocalValue(UIElement.CacheModeProperty) != DependencyProperty.UnsetValue) return;
                var box = new Rect(text.TranslatePoint(default, view), text.RenderSize);
                double area = Math.Ceiling(box.Width * scale) * Math.Ceiling(box.Height * scale);
                if (area <= 0 || area > pixels || !viewport.IntersectsWith(box)) return;
                pixels -= area;
                cache ??= new MovingText(scale * DipsPerInch / systemDpi);
                cache.words.Add(text);
                text.CacheMode = cache.picture;
                return;
            }
            int count = VisualTreeHelper.GetChildrenCount(node);
            for (int i = 0; i < count && left > 0 && pixels > 0; i++) Visit(VisualTreeHelper.GetChild(node, i));
        }
    }

    public void Clear()
    {
        foreach (var text in words)
            if (text.CacheMode == picture) text.ClearValue(UIElement.CacheModeProperty);
    }

    [DllImport("user32.dll")] private static extern uint GetDpiForSystem();
}
