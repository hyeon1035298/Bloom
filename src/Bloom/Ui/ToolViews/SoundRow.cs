using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.App;
using Bloom.Search;

namespace Bloom.Ui;

/// The system window's mixer as one launcher row. Let it grow when the programs need another line.
internal static class SoundRow
{
    public static Row Make(ResultItem item, PcMixerView view, PcState pc, Action<string> pick)
    {
        var card = new Border
        {
            Padding = new Thickness(8, 16, 8, 14),
            Background = Brushes.Transparent,
            Child = view,
        };
        card.PreviewMouseLeftButtonDown += (_, _) => pick(item.Id);
        card.MouseLeftButtonUp += (_, e) => e.Handled = true; // a press beside the sliders is not a mute
        return new Row(item, double.NaN)
        {
            Margin = new Thickness(LauncherSpace.Side, 0, LauncherSpace.Side, 0),
            Padding = default,
            Role = () => Radii.Raised,
            Rest = Theme.P.Pane,
            Background = Theme.P.Pane,
            Child = card,
            Tag = pc,
        };
    }
}
