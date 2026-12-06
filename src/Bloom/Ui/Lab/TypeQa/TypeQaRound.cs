namespace Bloom.Ui;

/// One measured round of a type-qa session: its number (0 = the input as given), the round whose picture it moved
/// glyphs of (-1 for round 0), its report.json and the picture it measured (full paths), and the report read back.
internal sealed record TypeQaRound(int Number, int From, string Report, string Picture, TypeQaReport Parsed);
