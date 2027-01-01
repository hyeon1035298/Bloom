using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using Bloom.Core;
using Bloom.Native;

namespace Bloom.Ui;

/// The still pictures of open windows a preview shows, each taken once off the UI thread and kept in memory alone while
/// the preview is seen: drawn anew it has them at once, and the next opening takes them again. On the UI thread.
internal static class WindowPictures
{
    private static readonly Dictionary<(IntPtr Window, int Wide, int High), Task<ImageSource?>> Taken = [];
    private static Func<IntPtr, ImageSource?>? madeUp;

    /// Whether the picture for such a place is at hand or on its way: `Of` then has none taken.
    public static bool Has(IntPtr window, int wide, int high) => madeUp is not null || Taken.ContainsKey((window, wide, high));

    /// The window's picture for a place of `wide` × `high` pixels; null where none can be taken.
    public static Task<ImageSource?> Of(IntPtr window, int wide, int high)
    {
        if (madeUp is not null) return Task.FromResult(madeUp(window));
        if (Taken.TryGetValue((window, wide, high), out var known)) return known;
        return Taken[(window, wide, high)] = Task.Run(() => Take(window, wide, high));
    }

    /// The pictures go when `preview`, which shows them, is no longer seen.
    public static void KeptWhile(FrameworkElement preview) => preview.IsVisibleChanged += (_, _) =>
    {
        if (!preview.IsVisible) Taken.Clear();
    };

    /// QA pictures and tests: drawn pictures in the place of real ones; null gives those back.
    public static void SetForQa(Func<IntPtr, ImageSource?>? pictures) => madeUp = pictures;

    private static ImageSource? Take(IntPtr window, int wide, int high)
    {
        try
        {
            return WindowPicture.Take(window, wide, high);
        }
        catch (Exception e)
        {
            Log.Error("window picture", e);
            return null;
        }
    }
}
