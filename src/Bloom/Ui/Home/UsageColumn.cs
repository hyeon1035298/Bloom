using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// Extra commands fill complete rows without increasing the minimum height of the page.
internal sealed class UsageColumn : DockPanel
{
    public const double RowHeight = 36;
    private int extra;

    public UsageColumn(StackPanel rows, int count, Func<SysEntry, FrameworkElement> make)
    {
        var commands = HomeCommands.Shown();
        int minimum = Math.Min(count, commands.Count);
        void Fill(int visible)
        {
            while (rows.Children.Count < visible) rows.Children.Add(make(commands[rows.Children.Count]));
            if (rows.Children.Count > visible)
            {
                if (visible > 0 && rows.IsKeyboardFocusWithin &&
                    rows.Children.Cast<UIElement>().Skip(visible).Any(row => row.IsKeyboardFocusWithin))
                    rows.Children[visible - 1].MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
                rows.Children.RemoveRange(visible, rows.Children.Count - visible);
            }
            extra = visible - minimum;
        }
        Fill(minimum);
        SizeChanged += (_, e) =>
        {
            int more = (int)Math.Floor(Math.Max(0, e.NewSize.Height - DesiredSize.Height) / RowHeight);
            Fill(Math.Min(minimum + more, commands.Count));
        };
    }

    protected override Size MeasureOverride(Size constraint)
    {
        var size = base.MeasureOverride(new Size(constraint.Width, double.PositiveInfinity));
        return new Size(size.Width, size.Height - extra * RowHeight);
    }
}
