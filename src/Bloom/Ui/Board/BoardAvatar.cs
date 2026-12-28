using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui.Board;

/// The round tile that stands for a person in the board's chat and among those it is shared with: the first letter of
/// their name on a tint of their own (BoardInks.PersonTint), the same wherever they are named.
internal static class BoardAvatar
{
    public const double Size = 24;

    private const double Overlap = 6, RingWidth = 2;
    private const int MostShown = 4;

    public static SmoothBorder Of(string nick, double size = Size)
    {
        var tint = BoardInks.PersonTint(nick);
        var letter = Theme.Label(Letter(nick), 12, BoardPanelKit.Frozen(BoardPanelKit.InkOn(tint)), Theme.Semi, inBorder: true);
        letter.HorizontalAlignment = HorizontalAlignment.Center;
        return new SmoothBorder
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size / 2),
            Background = BoardPanelKit.Frozen(tint),
            VerticalAlignment = VerticalAlignment.Top,
            Child = letter,
        };
    }

    /// People side by side, each over the one before with a ring of the window's colour between; those past the fourth as
    /// a count.
    public static StackPanel Row(IReadOnlyList<string> nicks)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (string nick in nicks.Take(MostShown))
        {
            row.Children.Add(new SmoothBorder
            {
                CornerRadius = new CornerRadius((Size / 2) + RingWidth),
                Background = Theme.P.Solid,
                Padding = new Thickness(RingWidth),
                Margin = new Thickness(row.Children.Count == 0 ? 0 : -Overlap - (RingWidth * 2), 0, 0, 0),
                Child = Of(nick),
            });
        }
        if (nicks.Count > MostShown)
        {
            var more = Theme.T("+" + (nicks.Count - MostShown).ToString(CultureInfo.CurrentCulture), 12, Theme.P.TextDim, ellipsis: false);
            more.Margin = new Thickness(3, 0, 0, 0);
            row.Children.Add(more);
        }
        return row;
    }

    private static string Letter(string nick)
    {
        var name = new StringInfo(nick.Trim());
        return name.LengthInTextElements == 0 ? "?" : name.SubstringByTextElements(0, 1).ToUpper(CultureInfo.CurrentCulture);
    }
}
