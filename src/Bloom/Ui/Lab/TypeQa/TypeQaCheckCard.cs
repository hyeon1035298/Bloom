using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// One check of a type-qa report: its verdict, id and title, its summary line as the report words it, the rows of its
/// table that need a look (a pair's 고칠 값 and 더할 커닝, a glyph's offset, written as the report writes them), and its
/// first evidence picture, which opens full size.
internal sealed class TypeQaCheckCard : ContentControl
{
    /// Table rows shown on a card; the full table is in the report.
    public const int MaxRows = 4;

    private const int EvidenceDecodeWidth = 480;
    private const double EvidenceWidth = 168, EvidenceHeight = 96;

    public TypeQaCheckCard(TypeQaFinding f, Action<string> open)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var words = new StackPanel();
        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        head.Children.Add(TypeQaLook.Tag(f.Verdict));
        var title = Theme.T($"{f.Check} {f.Title}", TypeQaLook.Body, Theme.P.Text, Theme.Semi);
        title.Margin = new Thickness(10, 0, 0, 0);
        head.Children.Add(title);
        words.Children.Add(head);
        if (f.Summary.Length > 0) words.Children.Add(TypeQaLook.Text(f.Summary, 12.5, Theme.P.TextDim));
        if (f.Verdict is not (TypeQaVerdict.Pass or TypeQaVerdict.Measured))
        {
            var rows = f.Open().ToList();
            foreach (var row in rows.Take(MaxRows))
            {
                string line = string.Join(" · ", row.Where(c => c.Key != TypeQaFinding.VerdictColumn && c.Value.Length > 0 && c.Value != "—").Select(c => $"{c.Key} {c.Value}"));
                var t = TypeQaLook.Text(line, TypeQaLook.Small, Theme.P.TextFaint);
                t.FontFamily = Theme.Sans;
                t.Margin = new Thickness(0, 4, 0, 0);
                words.Children.Add(t);
            }
            if (rows.Count > MaxRows)
            {
                var more = TypeQaLook.Text(Tr($"외 {rows.Count - MaxRows}줄, 보고서에 있음", $"{rows.Count - MaxRows} more rows in the report"), TypeQaLook.Small, Theme.P.TextFaint);
                more.Margin = new Thickness(0, 4, 0, 0);
                words.Children.Add(more);
            }
        }
        grid.Children.Add(words);
        if (f.Evidence.Count > 0 && f.Evidence[0] is var ev && ChatView.TryLoadPicture(ev.Path, EvidenceDecodeWidth) is { } pic)
        {
            var image = new Image { Source = pic, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            var frame = new Border
            {
                Width = EvidenceWidth,
                Height = EvidenceHeight,
                Margin = new Thickness(16, 0, 0, 0),
                CornerRadius = Radii.Card(8),
                Background = Theme.P.Well,
                ClipToBounds = true,
                Child = image,
                Cursor = Cursors.Hand,
                ToolTip = ev.Caption.Length > 0 ? ev.Caption : null,
                VerticalAlignment = VerticalAlignment.Top,
            };
            frame.MouseLeftButtonUp += (_, e) =>
            {
                open(ev.Path);
                e.Handled = true;
            };
            Grid.SetColumn(frame, 1);
            grid.Children.Add(frame);
        }
        Content = TypeQaLook.Card(grid, new Thickness(16, 14, 14, 14));
        Margin = new Thickness(0, 0, 0, 10);
    }
}
