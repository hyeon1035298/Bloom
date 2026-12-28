using System.Windows.Interop;
using System.Windows.Media;
using Bloom.Native;

namespace Bloom.Ui;

/// Keeps a fault of WPF away that ends the program at a change of the theme. WPF lists each use of a brush and sorts the
/// list once it is over 150 long. One that has been shorter again since can miss a use that is removed (the mark "sorted"
/// of CPtrMultisetBase in its wpfgfx stays), and the brush's next colour then reaches something already freed. Only the
/// words' brushes have that many uses, in the settings and in long texts. A drawing nobody sees uses each of them 151
/// times, so that their lists are never shorter again.
internal static class WordInkHold
{
    private const int Uses = 151;

    private static HwndSource? window;

    public static void Start()
    {
        if (window is not null) return;
        var drawing = new DrawingVisual();
        using (var dc = drawing.RenderOpen())
            foreach (var ink in new[] { Theme.P.Text, Theme.P.TextDim, Theme.P.TextFaint, Theme.P.TextOnFrame })
                for (int i = 0; i < Uses; i++)
                    dc.DrawRectangle(ink, null, default);
        window = new HwndSource(new HwndSourceParameters("BloomWordInk") { ParentWindow = Win32.HWND_MESSAGE, Width = 0, Height = 0, WindowStyle = 0 }) { RootVisual = drawing };
    }
}
