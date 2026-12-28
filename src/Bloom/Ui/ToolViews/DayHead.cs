using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// What the calendar's day begins with: its date, as large as the month's name beside it, and under it how far off it is
/// and how much is on it.
internal static class DayHead
{
    /// The room over the headers further down the day, past their own.
    public const double Gap = 16;

    /// From the search line to the top of the date and of the month's name.
    public const double Top = 18;

    public const double TitleSize = TextSize.Name;

    /// Put at the top of `list`, whose rows go on under it.
    public static Panel In(Panel list, string title, string about)
    {
        var words = CardRow.Words(Theme.T(title, TitleSize, Theme.P.Text, Theme.Semi), Theme.T(about, TextSize.Note, Theme.P.TextFaint), -2);
        words.Margin = new Thickness(LauncherSpace.Side, Top - LauncherSpace.BareTop, LauncherSpace.Side, 20);
        list.Children.Add(words);
        return list;
    }
}
