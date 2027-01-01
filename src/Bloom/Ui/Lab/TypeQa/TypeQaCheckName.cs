namespace Bloom.Ui;

/// A check's short name for the left column; its full title, as the report words it, is the row's tip and stands on the
/// check's page.
internal static class TypeQaCheckName
{
    public static string Short(TypeQaFinding f) => Short(f.Check, f.Title);

    public static string Short(string check, string title) => check switch
    {
        "I2" => Tr("줄 맞춤", "Line fit"),
        "I3" => Tr("크기", "Size"),
        "I5" => Tr("획 굵기", "Stroke weight"),
        "I6" => Tr("버전 대조", "Version diff"),
        "I7" => Tr("자간", "Letter spacing"),
        "I8" => Tr("기준선", "Baseline"),
        "K1" => Tr("좌우 여백", "Side bearings"),
        "K2" => Tr("공백 폭", "Space widths"),
        "K3" => Tr("커닝", "Kerning"),
        "K4" => Tr("글자 충돌", "Collisions"),
        "K5" => Tr("쌍 간격", "Pair spacing"),
        "K6" => Tr("음절 묶음", "Syllable grouping"),
        "K7" => Tr("숫자 폭", "Digit widths"),
        _ => title.Split('(')[0].Trim(), // one a later engine adds
    };
}
