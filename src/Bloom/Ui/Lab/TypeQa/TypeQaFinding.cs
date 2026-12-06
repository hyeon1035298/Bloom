using System.Collections.Generic;

namespace Bloom.Ui;

/// One check's result in report.json: its id (I2, K4 …), title, verdict, one-line summary and fix direction in the
/// report's own words, its evidence pictures, and its table rows (column → value, the report's hidden "_" columns
/// left out, in the report's column order).
internal sealed record TypeQaFinding(
    string Check,
    string Title,
    string Verdict,
    string Summary,
    string Fix,
    IReadOnlyList<TypeQaEvidence> Evidence,
    IReadOnlyList<IReadOnlyList<KeyValuePair<string, string>>> Items)
{
    /// The rows that need a look (their own 판정 is neither 통과 nor 측정값), or every row of a table without that column.
    public IEnumerable<IReadOnlyList<KeyValuePair<string, string>>> Open()
    {
        foreach (var row in Items)
        {
            string? verdict = null;
            foreach (var (k, v) in row)
                if (k == VerdictColumn) verdict = v;
            if (verdict is not (TypeQaVerdict.Pass or TypeQaVerdict.Measured)) yield return row;
        }
    }

    /// The column of a row's own verdict.
    public const string VerdictColumn = "판정";
}
