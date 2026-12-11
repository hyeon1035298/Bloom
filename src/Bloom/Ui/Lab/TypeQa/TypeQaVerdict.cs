namespace Bloom.Ui;

/// type-qa's verdict words as its report writes them (report.json `verdict`), and the words the screen shows for them.
internal static class TypeQaVerdict
{
    public const string Fix = Lab.TypeQaVerdicts.Fix, Review = Lab.TypeQaVerdicts.Review, Pass = Lab.TypeQaVerdicts.Pass, Measured = Lab.TypeQaVerdicts.Measured;

    /// The verdict in the screen's language; one the engine adds later shows as it came.
    public static string Name(string verdict) => verdict switch
    {
        Fix => Tr("수정", "To fix"),
        Review => Tr("확인 필요", "To check"),
        Pass => Tr("통과", "Passed"),
        Measured => Tr("측정값", "Measured"),
        _ => verdict,
    };
}
