using System;
using System.Windows;
using Bloom.App;
using Bloom.Search;

namespace Bloom.Ui;

/// The system window's mixer as one launcher row. Let it grow when the programs need another line.
internal static class SoundRow
{
    public static Row Make(ResultItem item, PcMixerView view, PcState pc, Action<string> pick)
    {
        var card = new MixerSheet(view);
        card.PreviewMouseLeftButtonDown += (_, _) => pick(item.Id);
        card.MouseLeftButtonUp += (_, e) => e.Handled = true; // a press beside the sliders is not a mute
        var row = new Row(item, double.NaN)
        {
            Margin = new Thickness(LauncherSpace.Side, 0, LauncherSpace.Side, 0),
            Padding = default,
            Role = () => Radii.Raised,
            Background = Theme.P.Pane,
            Child = card,
            Tag = pc,
            // as high as its rows come to, which go by the view's height
            HeightIn = list =>
            {
                card.Most = SystemDensity.At(list).Volume;
                return double.NaN;
            },
        };
        // chosen, the sheet stays as it is: the volume that Enter and the arrows act on is lit instead
        row.OwnLook = on =>
        {
            row.Background = Theme.P.Pane;
            card.Chosen = on;
        };
        CardRow.Outline(row);
        return row;
    }
}
