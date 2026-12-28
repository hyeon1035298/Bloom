using System.Windows;
using System.Windows.Media.Effects;

namespace Bloom.Ui;

/// What lies behind an open picker or panel steps back where it is: blurred and dimmed at its own size, so nothing moves
/// and the card over it reads alone.
internal static class Veil
{
    /// A conversation behind a picker.
    private const double PickerBlur = 21, PickerShown = 0.4;

    /// A whole window behind a panel in its middle.
    private const double PanelBlur = 15, PanelShown = 0.5;

    public static void Set(UIElement behind, bool on) => Set(behind, on, PickerBlur, PickerShown);

    public static void SetBehindPanel(UIElement behind, bool on) => Set(behind, on, PanelBlur, PanelShown);

    private static void Set(UIElement behind, bool on, double blur, double shown)
    {
        behind.Effect = on ? new BlurEffect { Radius = blur, RenderingBias = RenderingBias.Performance } : null;
        behind.Opacity = on ? shown : 1;
    }
}
