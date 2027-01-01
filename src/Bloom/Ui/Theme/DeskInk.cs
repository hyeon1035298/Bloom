using System.Windows.Media;

namespace Bloom.Ui;

/// PC level buttons share these brushes so they update in place when the theme changes.
internal sealed class DeskInk
{
    public readonly SolidColorBrush Picked = new(), PickedInk = new();

    /// In a contrast theme only a picked control has its own ink.
    public void SystemContrast(Color lit, Color on)
    {
        Picked.Color = lit;
        PickedInk.Color = on;
    }

    public void Apply(bool dark)
    {
        Set(Picked, dark ? 0xFF50535E : 0xFFB4B6C2);
        Set(PickedInk, dark ? 0xFFF4F4F6 : 0xFF1B1D22);
    }

    private static void Set(SolidColorBrush b, uint argb) => b.Color = Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);
}
