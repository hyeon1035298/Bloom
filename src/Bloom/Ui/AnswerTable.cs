using System.Linq;
using System.Windows;
using System.Windows.Documents;
using Bloom.Core;

namespace Bloom.Ui;

/// A table of an answer (Markdown.Wide.cs), as wide as its words need: each column stands at the width of its own. In a
/// column of text too narrow for that it takes the whole of it, shared out by what the columns hold
/// (MdParser.ColumnShares), and long cells wrap. A document knows no such width of its own, so the box the document is in
/// tells its tables how much room there is before it lays them out (ReadText).
internal class AnswerTable : Table
{
    /// A column's words are counted up to the next of these, so a table still being written keeps its columns where they
    /// are while rows of about the same length come in.
    private const double Step = 32;

    /// The least room at the end of a column's longest line, for the rounding of its letters.
    private const double Spare = 2;

    private double[] own = [], shares = [];
    private bool? whole;

    private double Needs => own.Sum() + Padding.Left + Padding.Right;

    /// The width a column of these words stands at, without the room to the next one.
    public static double ColumnOf(double words) => System.Math.Ceiling((words + Spare) / Step) * Step;

    /// `words`: the width of each column's longest line. A table that is given none has columns of its own making.
    public void Fit(double[] words, double gap)
    {
        double[] stand = [.. words.Select(ColumnOf)];
        shares = MdParser.ColumnShares(stand);
        own = [.. stand.Select((w, c) => c == stand.Length - 1 ? w : w + gap)];
        Lay(false);
    }

    /// The tables among `blocks` (a quote's too) laid for a column of text `width` wide.
    public static void Fit(BlockCollection blocks, double width)
    {
        foreach (var block in blocks)
        {
            if (block is AnswerTable { own.Length: > 0 } table) table.Lay(table.Needs > width);
            else if (block is Section { Blocks: var inner, BorderThickness: var line, Padding: var room }) Fit(inner, width - line.Left - room.Left - line.Right - room.Right);
        }
    }

    private void Lay(bool all)
    {
        if (whole == all) return;
        whole = all;
        if (Columns.Count == 0)
            foreach (double _ in own) Columns.Add(new TableColumn());
        for (int c = 0; c < own.Length; c++) Columns[c].Width = all ? new GridLength(shares[c], GridUnitType.Star) : new GridLength(own[c]);
    }
}
