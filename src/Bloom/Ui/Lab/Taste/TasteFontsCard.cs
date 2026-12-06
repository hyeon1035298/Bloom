using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Lab;

namespace Bloom.Ui;

/// 글꼴: for each family a specimen set in it (when this PC has it), its name, what it is used for and its weights.
internal static class TasteFontsCard
{
    private const double SampleSize = 24, SampleWidth = 72;

    public static TasteCard Make(TasteSummary summary)
    {
        var list = new StackPanel();
        foreach (var font in summary.Fonts) list.Children.Add(Row(font, list.Children.Count > 0));
        return new TasteCard(list, Tr("글꼴", "Fonts"));
    }

    private static FrameworkElement Row(TasteFont font, bool gap)
    {
        // the face by name, then Bloom's own fonts behind it: a face this PC lacks still draws the sample
        var sample = Theme.T("가Ag", SampleSize, Theme.P.Text, FontWeight.FromOpenTypeWeight(font.Weights.Count > 0 ? font.Weights[^1] : 400), false);
        sample.FontFamily = new FontFamily(font.Family + ", Segoe UI, Malgun Gothic");
        sample.Width = SampleWidth;
        var name = Theme.T(font.Family, 12.5, Theme.P.Text, Theme.Regular, true);
        string weights = font.Weights.Count > 0 ? string.Join(" ", font.Weights) : "";
        string use = string.Join(", ", new[] { font.Use, weights }.Where(s => s.Length > 0));
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(name);
        if (use.Length > 0) words.Children.Add(Theme.T(use, 11, Theme.P.TextFaint, Theme.Regular, true));
        var row = new Grid { Margin = new Thickness(0, gap ? 10 : 0, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(words, 1);
        row.Children.Add(sample);
        row.Children.Add(words);
        return row;
    }
}
