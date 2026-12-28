using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// The home's cards and what lies flat on its plates but is chosen like a row (a timer, the volume, a start button of
/// 디자인 실험실).
internal static class HomeCard
{
    /// No card whose height can be set gets lower than this, whatever form it has for a low one.
    public const double Least = 96;

    /// A row with a layout of its own: `rest` its fill while neither chosen nor under the pointer (Transparent: it lies on
    /// the plate). `ground`: what shows it in the row's place, where its plane is larger than the row.
    public static void Dress(Row row, FrameworkElement content, Brush rest, SmoothBorder? ground = null)
    {
        bool was = false;
        var pointed = ReferenceEquals(rest, Brushes.Transparent) ? Theme.P.Hover : Theme.P.BtnHover;
        row.Child = content;
        row.OwnLook = selected =>
        {
            (ground ?? row).Background = selected ? Theme.P.Selected : row.IsMouseOver ? pointed : rest;
            if (selected == was) return;
            was = selected;
            SelectedTone.Set(content, selected);
        };
        row.Background = rest;
    }
}
