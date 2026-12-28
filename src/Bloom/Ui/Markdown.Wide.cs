using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Core;

namespace Bloom.Ui;

/// A table and a code block of an answer drawn across the launcher's width (WideAnswer).
internal static partial class Markdown
{
    /// Code on its own dark ground with an icon alone to copy it, level with its first line.
    private static SmoothBorder WideCode(string code, string lang)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(CodeText(code, WideAnswer.CodeText, WideAnswer.CodeLine));
        if (lang.Length > 0)
        {
            var name = Theme.T(lang, WideAnswer.HeadText, Theme.P.TextFaint, ellipsis: false);
            name.Height = WideAnswer.CodeLine;
            name.VerticalAlignment = VerticalAlignment.Top;
            name.Margin = new Thickness(WideAnswer.ColumnGap, 0, 0, 0);
            Grid.SetColumn(name, 1);
            grid.Children.Add(name);
        }
        const double over = (WideAnswer.CopyArea - WideAnswer.CodeLine) / 2, past = (WideAnswer.CopyArea - WideAnswer.CopyIconSize) / 2;
        var copy = CopyIcon(code, Tr("복사", "Copy"));
        copy.VerticalAlignment = VerticalAlignment.Top;
        copy.Margin = new Thickness(8, -over, -past, -over); // the icon ends on the block's inside, not its press area
        Grid.SetColumn(copy, 2);
        grid.Children.Add(copy);
        return new SmoothBorder
        {
            Background = Theme.P.CodeWell,
            Role = () => Radii.Block,
            Padding = WideAnswer.CodePad,
            Child = grid,
        };
    }

    /// An icon that copies `text`, a check in its place for a moment once it has.
    internal static InvokeBorder CopyIcon(string text, string tip)
    {
        var icon = Theme.Glyph(Search.G.Copy, WideAnswer.CopyIconSize, Theme.P.TextDim);
        Action press = null!;
        var b = new InvokeBorder(() => press())
        {
            Child = icon,
            Width = WideAnswer.CopyArea,
            Height = WideAnswer.CopyArea,
            Role = () => Radii.Key,
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            ToolTip = tip,
        };
        b.MouseEnter += (_, _) => b.Background = Theme.P.Hover;
        b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
        press = CopyOnPress(b, text, done => icon.Text = (done ? Search.G.Check : Search.G.Copy).ToString());
        return b;
    }

    /// A table open at its sides: faint heads, a line under each row. A column of percentages gets bars before it, over the
    /// width its other columns leave, the row with the greatest one standing out; any other is as wide as its words need
    /// (AnswerTable). `growing`: its last row is still being written. That row's cells are not yet what they will read, so
    /// they decide neither the bars nor a column of numbers, and are as wide as what will be left of them.
    private static AnswerTable WideTable(MdBlock t, Ctx ctx, bool growing)
    {
        var table = new AnswerTable { BorderBrush = Theme.P.Track, BorderThickness = new Thickness(0, 1, 0, 0) };
        int last = growing && t.Rows.Count > 1 ? t.Rows.Count - 1 : -1;
        var written = t;
        if (last > 0)
        {
            written = new MdBlock { Kind = MdKind.Table, Cols = t.Cols };
            written.Rows.AddRange(t.Rows.Take(last));
        }
        table.CellSpacing = 0;
        table.Margin = new Thickness(0, WideAnswer.TableAbove, 0, WideAnswer.TableBelow);
        table.Typography.NumeralAlignment = FontNumeralAlignment.Tabular;
        var shares = MdShares.Of(written);
        double greatest = shares?.Shares.Max() ?? 0;
        int peak = shares is { } s ? Peak(s.Shares, greatest) : -1;
        var numbers = Enumerable.Range(0, t.Cols).Select(c => MdShares.Numbers(written, c)).ToArray();
        var widths = new double[t.Cols];
        var cells = new Paragraph[t.Rows.Count, t.Cols];
        for (int r = 0; r < t.Rows.Count; r++)
            for (int c = 0; c < t.Cols; c++)
            {
                var p = ReadText.Paragraph(r == 0 ? WideAnswer.HeadText : ctx.Size, r - 1 == peak && r > 0 ? Theme.Semi : Theme.Regular);
                p.Margin = new Thickness(0);
                p.LineHeight = r == 0 ? WideAnswer.HeadLine : ctx.M.Line;
                if (r == 0) p.Foreground = Theme.P.TextFaint;
                if (c < t.Rows[r].Count) Inline(t.Rows[r][c], p.Inlines, ctx);
                bool open = r == last && c == t.Rows[r].Count - 1; // the cell being written
                widths[c] = Math.Max(widths[c], open ? TextWidth.Of(MdShares.Unmarked(t.Rows[r][c]), p.FontSize, p.FontWeight) : Width(p.Inlines));
                cells[r, c] = p;
            }
        double[] beside = widths.Select((w, c) => Math.Ceiling(Math.Max(w + 1, numbers[c] ? WideAnswer.NumbersColumn : WideAnswer.WordsColumn))).ToArray();
        int bars = shares is { } found && beside.Sum() <= WideAnswer.BesideBars ? found.Column : -1;
        var group = new TableRowGroup();
        table.RowGroups.Add(group);
        for (int r = 0; r < t.Rows.Count; r++)
        {
            var row = new TableRow();
            var line = Theme.P.Line;
            double free = r == 0 ? WideAnswer.HeadHeight - WideAnswer.HeadLine : WideAnswer.RowHeight - ctx.M.Line; // the row's line in it
            for (int c = 0; c < t.Cols; c++)
            {
                if (c == bars) row.Cells.Add(WideCell(new BlockUIContainer(Bar(r == 0 || r == last ? null : shares!.Value.Shares[r - 1], greatest, ctx.M.Line)), free, false, line));
                if (numbers[c]) cells[r, c].TextAlignment = TextAlignment.Right; // their digits under one another
                row.Cells.Add(WideCell(cells[r, c], free, c == t.Cols - 1, line));
            }
            group.Rows.Add(row);
        }
        if (bars < 0)
        {
            table.Fit(widths, WideAnswer.ColumnGap);
            return table;
        }
        for (int c = 0; c < t.Cols; c++)
        {
            // a star beside fixed widths is a percent of the table here, not a share of what is left: a hundred take all of it
            if (c == bars) table.Columns.Add(new TableColumn { Width = new GridLength(100, GridUnitType.Star) });
            table.Columns.Add(new TableColumn { Width = new GridLength(beside[c] + (c == t.Cols - 1 ? 0 : WideAnswer.ColumnGap)) });
        }
        return table;
    }

    /// The row whose share is greatest; none when two are.
    private static int Peak(double[] shares, double greatest)
    {
        int at = Array.IndexOf(shares, greatest);
        return Array.LastIndexOf(shares, shares[at]) == at ? at : -1;
    }

    /// `free`: what the row has over its line of text; `last`: in the row; `line`: under it, or none.
    private static TableCell WideCell(Block content, double free, bool last, Brush? line)
    {
        double under = Math.Floor(free / 2) - 1;
        return new TableCell(content) { Padding = new Thickness(0, free - 1 - under, last ? 0 : WideAnswer.ColumnGap, under), BorderBrush = line ?? Theme.P.Line, BorderThickness = new Thickness(0, 0, 0, line is null ? 0 : 1) };
    }

    /// Compare rows against the largest completed share. The numbers (and a copy of them) are the actual percentages.
    /// A placeholder keeps the column in the header and the row still being written out of a copy (ReadText.SelectedText).
    private static FrameworkElement Bar(double? share, double greatest, double line)
    {
        if (share is not { } percent) return new Border { Height = WideAnswer.HeadLine };
        return new Border
        {
            Height = line,
            Child = new GaugeBar(10) { Share = greatest > 0 ? percent / greatest : 0, VerticalAlignment = VerticalAlignment.Center },
        };
    }
}
