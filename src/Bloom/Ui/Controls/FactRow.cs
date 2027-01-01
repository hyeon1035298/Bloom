using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Bloom.Ui;

/// A few facts about something, side by side: each a small faint name over its value. As many in a line as its width
/// holds, evenly shared, and what does not fit goes on in lines under it as full as the first. A value longer than its
/// place is cut, a path at its front, and shown whole in its tooltip.
internal sealed class FactRow : Panel
{
    private const double Gap = 16, LineGap = 14, FactMin = 150;

    public void Add(string label, string value) => Insert(Children.Count, label, value);

    /// A fact known later than the others (a picture's size, once it is decoded), in its place among them.
    public void Insert(int at, string label, string value)
    {
        var fact = new StackPanel();
        var name = Theme.T(label, 12, Theme.P.TextFaint);
        name.Margin = new Thickness(0, 0, 0, 3);
        fact.Children.Add(name);
        bool path = value.Contains('\\');
        var words = Theme.T(path ? value : Core.Hangul.KeepAll(value), 14, Theme.P.Text, Theme.Regular);
        words.ToolTip = value;
        Typography.SetNumeralAlignment(words, FontNumeralAlignment.Tabular);
        fact.Children.Add(path ? new FolderText(words) : words);
        Children.Insert(Math.Clamp(at, 0, Children.Count), fact);
    }

    /// The facts in one line, in a row `width` wide.
    private int Columns(double width)
    {
        int count = Math.Max(1, InternalChildren.Count);
        int most = double.IsInfinity(width) ? count : Math.Clamp((int)((width + Gap) / (FactMin + Gap)), 1, count);
        int lines = (count + most - 1) / most;
        return (count + lines - 1) / lines;
    }

    /// The last one with a line of its own has the whole of it (an address).
    private bool Alone(int i, int columns) => i % columns == 0 && i == InternalChildren.Count - 1;

    protected override Size MeasureOverride(Size availableSize)
    {
        int columns = Columns(availableSize.Width);
        double each = double.IsInfinity(availableSize.Width) ? FactMin : Math.Max(0, (availableSize.Width - (columns - 1) * Gap) / columns);
        double tall = 0, line = 0;
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            InternalChildren[i].Measure(new Size(Alone(i, columns) ? availableSize.Width : each, double.PositiveInfinity));
            line = Math.Max(line, InternalChildren[i].DesiredSize.Height);
            if (i % columns != columns - 1 && i != InternalChildren.Count - 1) continue;
            tall += line + (i >= columns ? LineGap : 0);
            line = 0;
        }
        return new Size(columns * each + (columns - 1) * Gap, tall);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        int columns = Columns(finalSize.Width);
        double each = Math.Max(0, (finalSize.Width - (columns - 1) * Gap) / columns), y = 0, line = 0;
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            var fact = InternalChildren[i];
            fact.Arrange(new Rect(i % columns * (each + Gap), y, Alone(i, columns) ? finalSize.Width : each, fact.DesiredSize.Height));
            line = Math.Max(line, fact.DesiredSize.Height);
            if (i % columns != columns - 1) continue;
            y += line + LineGap;
            line = 0;
        }
        return finalSize;
    }
}
