using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Bloom.Ui;

/// A colour in the left column: its swatch, a name when it has one, its code and what is at the end (its share). A click
/// copies the code and the row says so for a moment; with `picked` the row chooses the colour too.
internal sealed class StudioColourRow : StudioChoice
{
    private const double Swatch = 20;

    private readonly DispatcherTimer back = new() { Interval = LabClipboard.FlashFor };
    private readonly TextBlock end = StudioRow.Meta("");

    public StudioColourRow(string hex, string? name, string tail, Func<string, bool> copy, Action? picked = null)
    {
        Height = PickerSpace.Row;
        if (picked is null) IsOn = null;
        Margin = new Thickness(8, 0, 8, 0);
        Padding = new Thickness(10, 0, 10, 0);
        ToolTip = Tr("누르면 hex 복사", "Click to copy hex");
        var row = new DockPanel();
        var swatch = StudioColour.Swatch(hex, Swatch);
        swatch.Margin = new Thickness(0, 0, 10, 0);
        row.Children.Add(swatch);
        end.Text = tail;
        DockPanel.SetDock(end, Dock.Right);
        row.Children.Add(end);
        row.Children.Add(ToolWords.Name(name ?? hex));
        Child = row;
        back.Tick += (_, _) =>
        {
            back.Stop();
            end.Text = tail;
        };
        Bind(() =>
        {
            picked?.Invoke();
            if (copy(hex))
            {
                end.Text = LabClipboard.Done;
                back.Stop();
                back.Start();
            }
        }, name is null ? hex : $"{name} {hex}");
    }
}
