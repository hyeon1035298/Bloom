using System;
using System.Threading.Tasks;
using System.Windows;
using Bloom.App;
using Bloom.Search;

namespace Bloom.Ui;

/// The actions beside the switches. Ask for the size of the bin only when its row is on screen.
internal static class CommandCard
{
    public static Row Make(ResultItem item, char glyph, Func<Task<long?>>? size)
    {
        var row = DeviceRow.Make(item, glyph, false, 40);
        row.ToolTip = item.Subtitle;
        if (size is null) return row;
        var bytes = Theme.T("", TextSize.Small, Theme.P.TextFaint);
        bytes.Margin = new Thickness(SystemLines.EndGap, 0, 0, 0);
        row.Add(bytes, GridLength.Auto);
        row.IsVisibleChanged += async (_, _) =>
        {
            if (row.IsVisible && await size() is { } value) bytes.Text = Engine.Size(value);
        };
        return row;
    }
}
