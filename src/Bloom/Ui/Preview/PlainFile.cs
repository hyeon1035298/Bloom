using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Bloom.Search;

namespace Bloom.Ui;

/// What the preview of a file has where nothing in the file can be shown (Detail.Plain): its icon, and under it what the
/// file is, a name and its value in each line, last the app Windows opens it with. That one takes a moment to find out, so
/// it is asked beside the UI thread; its line stands from the start and nothing moves when it comes.
internal sealed class PlainFile : StackPanel
{
    private const double IconSize = 64, UnderIcon = 22, LineHeight = 28, NameSize = 13, ValueSize = 14, NameGap = 20;

    /// The least room of the values: most apps' names fit.
    private const double LeastValues = 200;

    /// As wide as the lines get in a wide pane, and the room left around them all.
    private const double MostWide = 420, Side = 24, Around = 22;

    private readonly Image icon = new() { Width = IconSize, Height = IconSize, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly ColumnDefinition values = new() { Width = new GridLength(1, GridUnitType.Star), MinWidth = LeastValues };
    private readonly double names; // as wide as they are, with the gap after them

    public PlainFile(Detail d)
    {
        VerticalAlignment = VerticalAlignment.Top;
        HorizontalAlignment = HorizontalAlignment.Center;
        MaxWidth = MostWide;
        Margin = new Thickness(Side, Around, Side, Around);
        RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
        Children.Add(icon);
        var lines = new Grid { Margin = new Thickness(0, UnderIcon, 0, 0) };
        lines.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        lines.ColumnDefinitions.Add(values);
        foreach (var (label, value) in Lines(d))
        {
            names = Math.Max(names, Math.Ceiling(TextWidth.Of(label, NameSize, Theme.Regular)) + NameGap);
            var words = Line(lines, label, value ?? "", label == FolderName);
            if (value is null && d.Opener is { } ask) Fill(words, ask);
        }
        Children.Add(lines);
    }

    /// In a narrow pane the values have what the names leave, and end in an ellipsis there instead of past the pane's edge.
    protected override Size MeasureOverride(Size constraint)
    {
        values.MinWidth = Math.Clamp(constraint.Width - names, 0, LeastValues);
        return base.MeasureOverride(constraint);
    }

    /// The file's icon, once the shell has handed it over; its place is kept until then.
    public ImageSource Icon
    {
        set => icon.Source = value;
    }

    public static string FolderName => Tr("폴더", "Folder");

    /// The names and values of the lines, from the top; no value: not known yet.
    internal static IEnumerable<(string label, string? value)> Lines(Detail d)
    {
        foreach (var (label, value) in d.Plain ?? []) yield return (label, value);
        if (d.Opener is not null) yield return (Tr("여는 앱", "Opens with"), null);
    }

    private static TextBlock Line(Grid lines, string label, string value, bool folder)
    {
        int row = lines.RowDefinitions.Count;
        lines.RowDefinitions.Add(new RowDefinition { Height = new GridLength(LineHeight) });
        var name = Theme.T(label, NameSize, Theme.P.TextFaint, ellipsis: false);
        name.Margin = new Thickness(0, 0, NameGap, 0);
        Grid.SetRow(name, row);
        lines.Children.Add(name);
        var words = Theme.T(value, ValueSize, Theme.P.Text);
        if (value.Length > 0) words.ToolTip = value;
        Typography.SetNumeralAlignment(words, FontNumeralAlignment.Tabular);
        FrameworkElement shown = folder ? new FolderText(words) { VerticalAlignment = VerticalAlignment.Center } : words;
        Grid.SetRow(shown, row);
        Grid.SetColumn(shown, 1);
        lines.Children.Add(shown);
        return words;
    }

    private static async void Fill(TextBlock words, Func<string?> ask)
    {
        string? app = await Task.Run(ask);
        if (words.ActualWidth > 0) words.MaxWidth = words.ActualWidth; // a long name is cut: a wider line would move them all
        words.Text = app ?? Tr("없음", "None");
        words.ToolTip = words.Text;
    }
}
