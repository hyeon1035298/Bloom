using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Lab;

namespace Bloom.Ui;

/// The catalog's devices as one list, each with its small outline: a click picks one, the chosen one is lit.
internal sealed class FramesDeviceList : StackPanel
{
    private const double RowHeight = 28;

    private readonly List<(string id, SmoothBorder row)> rows = new();
    private string chosen = "";

    public event Action<string>? Picked;

    public FramesDeviceList()
    {
        foreach (var d in DeviceCatalog.All)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var icon = FramesDeviceIcon.Of(d, Theme.P.TextDim);
            icon.Margin = new Thickness(0, 0, 10, 0);
            line.Children.Add(icon);
            line.Children.Add(Theme.T(d.Label, 12.5, Theme.P.Text, Theme.Regular, false));
            var row = new SmoothBorder
            {
                Height = RowHeight,
                Padding = new Thickness(10, 0, 8, 0),
                Role = () => Radii.Row(7),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                Child = line,
            };
            string id = d.Id;
            row.MouseEnter += (_, _) =>
            {
                if (id != chosen) row.Background = Theme.P.Hover;
            };
            row.MouseLeave += (_, _) => row.Background = id == chosen ? Theme.P.Selected : Brushes.Transparent;
            row.MouseLeftButtonUp += (_, e) =>
            {
                Pick(id);
                Picked?.Invoke(id);
                e.Handled = true;
            };
            rows.Add((d.Id, row));
            Children.Add(row);
        }
    }

    /// Lights `id` without raising Picked.
    public void Pick(string id)
    {
        chosen = id;
        foreach (var (rowId, row) in rows) row.Background = rowId == id ? Theme.P.Selected : Brushes.Transparent;
    }
}
