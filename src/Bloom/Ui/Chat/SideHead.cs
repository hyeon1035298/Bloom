using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Search;

namespace Bloom.Ui;

/// A head over one of the side's lists (최근 대화, T3 프로젝트): a title, and at its end the button that adds to it. One
/// whose list folds shows its arrow while it is folded or under the pointer.
internal static class SideHead
{
    private const double ArrowSize = 9, ArrowGap = 7, ButtonSize = 24;

    /// `add`: the button at the end. `fold`: a press on the words folds the list under it (`folded`: it is now).
    /// `first`: nothing stands over it.
    public static FrameworkElement Make(string words, SmoothBorder add, bool first, bool folded = false, Action? fold = null)
    {
        var line = new Grid { Height = SideSpace.HeadHeight, Margin = new Thickness(SideSpace.Side, first ? SideSpace.HeadFirst : SideSpace.HeadAbove, SideSpace.Side, SideSpace.HeadBelow), Background = Brushes.Transparent };
        var said = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        said.Children.Add(Theme.T(words, SideSpace.HeadWords, Theme.P.TextOnFrame, Theme.Regular, false));
        line.Children.Add(said);
        add.Width = add.Height = ButtonSize;
        add.HorizontalAlignment = HorizontalAlignment.Right;
        add.VerticalAlignment = VerticalAlignment.Center;
        // a bare glyph stands where the rows' ends do
        double past = (ButtonSize - ArrowSize) / 2;
        add.Margin = new Thickness(0, (SideSpace.HeadHeight - ButtonSize) / 2, -past, (SideSpace.HeadHeight - ButtonSize) / 2);
        line.Children.Add(add);
        if (fold is null) return line;
        var arrow = Theme.Glyph(folded ? G.Right : G.Down, ArrowSize, Theme.P.TextOnFrame);
        arrow.VerticalAlignment = VerticalAlignment.Center;
        arrow.Margin = new Thickness(ArrowGap, 1, 0, 0);
        arrow.Visibility = folded ? Visibility.Visible : Visibility.Hidden;
        said.Children.Add(arrow);
        line.Cursor = Cursors.Hand;
        line.MouseEnter += (_, _) => arrow.Visibility = Visibility.Visible;
        line.MouseLeave += (_, _) => arrow.Visibility = folded ? Visibility.Visible : Visibility.Hidden;
        line.MouseLeftButtonUp += (_, e) =>
        {
            fold();
            e.Handled = true;
        };
        return line;
    }
}
