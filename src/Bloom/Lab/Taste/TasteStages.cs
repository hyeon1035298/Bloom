namespace Bloom.Lab;

internal static class TasteStages
{
    /// The stage's name in 작업 기록.
    public static string Name(this TasteStage stage) => stage switch
    {
        TasteStage.Measure => Tr("측정", "Measure"),
        TasteStage.Write => Tr("쓰기", "Write"),
        TasteStage.Check => Tr("검사", "Check"),
        _ => Tr("고치기", "Fix"),
    };
}
