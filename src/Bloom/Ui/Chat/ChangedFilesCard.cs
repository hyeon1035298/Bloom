using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Ai;
using Bloom.Search;

namespace Bloom.Ui;

/// The files a turn changed, a row each: its name, where it is, ticks for its share of the largest change, and the
/// lines added and taken out; the sums at the head. A long list shows its first rows until the rest is asked for.
internal sealed class ChangedFilesCard : SmoothBorder
{
    private const double HeadText = 13, RowHeight = 32, NameText = 13, Folder = 12, Counts = 12, Mark = 15, Gap = 10;
    private const double AddedLeast = 40, RemovedLeast = 34;

    /// The rows of a long list at first; one more than this is shown rather than folded into a line of its own.
    private const int Shown = 6;

    private const string AddedColumn = "added", RemovedColumn = "removed";

    private readonly ChangedFiles files;
    private readonly long peak;
    private readonly StackPanel rows = new();

    public ChangedFilesCard(ChangedFiles files)
    {
        this.files = files;
        peak = files.Files.Max(f => (long)f.Added + f.Removed);
        Background = Theme.P.Pane;
        BorderBrush = Theme.P.CardLine;
        BorderThickness = new Thickness(1);
        Role = () => Radii.Block;
        Padding = new Thickness(14, 6, 14, 8);
        Grid.SetIsSharedSizeScope(rows, true);
        rows.Children.Add(Row(null, files.Added, files.Removed));
        int first = files.Files.Count <= Shown + 1 ? files.Files.Count : Shown;
        Add(0, first);
        if (first < files.Files.Count) rows.Children.Add(More(first));
        Child = rows;
    }

    public bool Shows(ChangedFiles other) => ReferenceEquals(files, other);

    private void Add(int from, int to)
    {
        for (int i = from; i < to; i++) rows.Children.Add(Row(files.Files[i], files.Files[i].Added, files.Files[i].Removed));
    }

    private Border More(int first)
    {
        var words = Theme.T(Tr($"{files.Files.Count - first}개 더 보기", $"Show {files.Files.Count - first} more"), Folder, Theme.P.TextDim);
        var line = new Border { Height = RowHeight, Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = words };
        line.MouseEnter += (_, _) => words.Foreground = Theme.P.Text;
        line.MouseLeave += (_, _) => words.Foreground = Theme.P.TextDim;
        line.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            rows.Children.Remove(line);
            Add(first, files.Files.Count);
        };
        return line;
    }

    /// A file's row; null: the head, over the rows.
    private Border Row(ChangedFile? file, int added, int removed)
    {
        var cells = new Grid();
        cells.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cells.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        cells.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, SharedSizeGroup = AddedColumn });
        cells.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, SharedSizeGroup = RemovedColumn });
        if (file is null)
        {
            int count = files.Files.Count;
            cells.Children.Add(Theme.T(files.Cut ? Tr($"바뀐 파일 {count}개 이상", $"{count}+ files changed") : count == 1 ? Tr("바뀐 파일 1개", "1 file changed") : Tr($"바뀐 파일 {count}개", $"{count} files changed"), HeadText, Theme.P.Text, Theme.Medium));
        }
        else
        {
            cells.Children.Add(NameOf(file));
            var bar = new ChangeTicks(added, removed, peak) { Margin = new Thickness(0, 0, Gap, 0) };
            Grid.SetColumn(bar, 1);
            cells.Children.Add(bar);
        }
        Count(2, added, "+", Theme.P.Ok, Theme.Medium, AddedLeast);
        Count(3, removed, "\u2212", Theme.P.TextFaint, Theme.Regular, RemovedLeast);
        return new Border
        {
            Height = RowHeight,
            Background = Brushes.Transparent, // its tooltip is over the whole row
            Child = cells,
            ToolTip = file?.Path,
        };

        void Count(int column, int lines, string sign, Brush ink, FontWeight weight, double least)
        {
            var words = Theme.T(lines > 0 ? sign + lines.ToString("N0") : "", Counts, ink, weight, false);
            Typography.SetNumeralAlignment(words, FontNumeralAlignment.Tabular);
            words.MinWidth = least;
            words.TextAlignment = TextAlignment.Right;
            Grid.SetColumn(words, column);
            cells.Children.Add(words);
        }
    }

    private static DockPanel NameOf(ChangedFile file)
    {
        string path = file.Path.Replace('\\', '/');
        int cut = path.LastIndexOf('/');
        var line = new DockPanel { Margin = new Thickness(0, 0, Gap, 0) };
        var mark = Theme.Glyph(G.Document, Mark, Theme.P.TextFaint);
        mark.Margin = new Thickness(0, 0, Gap, 0);
        mark.VerticalAlignment = VerticalAlignment.Center;
        line.Children.Add(mark);
        line.Children.Add(Theme.T(path[(cut + 1)..], NameText, Theme.P.Text));
        var where = Theme.T(cut > 0 ? path[..cut] : "", Folder, Theme.P.TextFaint);
        where.Margin = new Thickness(Gap, 0, 0, 0);
        line.Children.Add(where);
        return line;
    }
}
