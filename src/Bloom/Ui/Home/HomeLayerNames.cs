using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// Names instead of a second title. In a narrow block the remaining count turns to the next name.
internal sealed class HomeLayerNames : Grid
{
    public HomeLayerNames(Section block, double room, Action? fold)
    {
        var keys = block.LayerKeys!;
        int active = Array.IndexOf(keys, block.HomeKey);
        void Turn(int by) => block.TurnLayer?.Invoke(keys[(active + by + keys.Length) % keys.Length]);
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        Background = Brushes.Transparent;
        Children.Add(line);
        PreviewMouseWheel += (_, e) =>
        {
            e.Handled = true;
            Turn(e.Delta < 0 ? 1 : -1);
        };
        InvokeBorder Add(string label, Action click, bool chosen)
        {
            var word = Theme.T(label, 14, chosen ? Theme.P.Text : Theme.P.TextDim, chosen ? Theme.Semi : Theme.Regular);
            word.VerticalAlignment = VerticalAlignment.Center;
            var b = new InvokeBorder(chosen && fold is not null ? fold : click)
            {
                Height = 28,
                Child = word,
                Cursor = Cursors.Hand,
                Background = chosen ? Theme.P.Btn : Brushes.Transparent,
                Padding = new Thickness(7, 0, 7, 0),
                CornerRadius = Radii.Control(28),
                Margin = new Thickness(line.Children.Count == 0 ? 0 : 4, 0, 0, 0),
            };
            b.TakeKeyboard();
            b.TakePointer();
            AutomationProperties.SetName(b, label);
            if (chosen) AutomationProperties.SetItemStatus(b, Tr("선택됨", "Selected"));
            line.Children.Add(b);
            return b;
        }
        foreach (string key in keys) Add(Home.Name(key), () => block.TurnLayer?.Invoke(key), key == block.HomeKey);
        line.Measure(new Size(double.PositiveInfinity, HomeGrid.Module));
        if (line.DesiredSize.Width <= room) return;
        line.Children.Clear();
        var current = Add(Home.Name(keys[active]), () => Turn(1), true);
        var more = Add($"+{keys.Length - 1}", () => Turn(1), false);
        more.Measure(new Size(double.PositiveInfinity, HomeGrid.Module));
        current.MaxWidth = Math.Max(0, room - more.DesiredSize.Width);
        more.ToolTip = string.Join(", ", keys.Where(k => k != block.HomeKey).Select(Home.Name));
    }
}
