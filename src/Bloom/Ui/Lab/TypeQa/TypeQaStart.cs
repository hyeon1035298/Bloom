using System.Collections.Generic;

namespace Bloom.Ui;

/// What the start panel hands over on 시작: the mode, its files as picked (full paths, in the mode's order), the answers
/// by question id (TypeQaArgs), the text of the glyphs (one line per text line) and the number of correction rounds.
internal sealed record TypeQaStart(string Mode, IReadOnlyList<string> Files, IReadOnlyDictionary<string, string> Answers, string Text, int Rounds);
