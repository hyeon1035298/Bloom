using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Bloom.App;

namespace Bloom.Ui;

/// The batteries of the PC and of its Bluetooth devices, a ring and its number for each, named when pointed at.
internal sealed class PcBatteryView : PcPartView
{
    private const double Ring = 22, Stroke = 0.115 * Ring, RingGap = 7, NoneSize = 13;

    /// How wide a battery is, the room between two, and how high a line of them.
    private const double Wide = 66, Between = 18, High = 34;

    private readonly List<StackPanel> cells = [];
    private readonly TextBlock none = Theme.T("", NoneSize, Theme.P.TextFaint);
    private List<PcBattery> shown = [];

    public PcBatteryView(PcState pc) : base(PcPart.Battery, pc)
    {
        Children.Add(none);
        Read();
    }

    protected override void Read()
    {
        none.Text = PcBattery.None(Pc);
        var all = PcBattery.All(Pc);
        if (all.SequenceEqual(shown)) return;
        shown = all;
        foreach (var cell in cells) Children.Remove(cell);
        cells.Clear();
        cells.AddRange(all.Select(CellOf));
        foreach (var cell in cells) Children.Add(cell);
        none.Visibility = all.Count == 0 ? Visibility.Visible : Visibility.Hidden;
        Regrow();
    }

    /// A battery's ring and its number.
    public static StackPanel CellOf(PcBattery battery)
    {
        var percent = Theme.T($"{battery.Percent}%", PcText.Window.Words, Theme.P.TextDim, ellipsis: false);
        percent.Margin = new Thickness(RingGap, 0, 0, 0);
        AutomationProperties.SetName(percent, $"{battery.Name} {battery.Percent}%");
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Background = System.Windows.Media.Brushes.Transparent, // named wherever it is pointed at
            ToolTip = battery.Name,
            Children = { new RingGauge(Theme.P.Mark, Ring, Stroke, battery.Percent / 100.0), percent },
        };
    }

    protected override (double Over, double Under) Free => ((High - Ring) / 2, (High - Ring) / 2);

    private static int Across(double width) => Math.Max(1, (int)((width + Between) / (Wide + Between)));

    private int Lines(double width) => Math.Max(1, (cells.Count + Across(width) - 1) / Across(width));

    protected override double Own(double width) => Lines(width) * High;

    protected override void Lay(Size room)
    {
        none.Measure(room);
        foreach (var cell in cells) cell.Measure(new Size(Wide, High));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        int across = Across(finalSize.Width);
        double top = (finalSize.Height - Lines(finalSize.Width) * High) / 2;
        for (int i = 0; i < cells.Count; i++) cells[i].Arrange(new Rect(i % across * (Wide + Between), top + i / across * High, Wide, High));
        none.Arrange(new Rect(finalSize));
        return finalSize;
    }
}
