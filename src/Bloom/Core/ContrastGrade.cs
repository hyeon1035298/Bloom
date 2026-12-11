namespace Bloom.Core;

/// The WCAG 2 grade of a text contrast ratio (ColorBook.Contrast): what the colour view's stage and the screen picker's
/// card print beside each ratio. The thresholds are WCAG's for text: 7:1 (AAA), 4.5:1 (AA), 3:1 (AA for large text).
/// The ratio is graded as computed, not as shown rounded, so 4.47 (shown 4.5) is still under AA.
internal static class ContrastGrade
{
    public const double Aaa = 7, Aa = 4.5, AaLarge = 3;

    public enum Level
    {
        Low,
        AaLarge,
        Aa,
        Aaa,
    }

    public static Level Of(double ratio) => ratio >= Aaa ? Level.Aaa : ratio >= Aa ? Level.Aa : ratio >= AaLarge ? Level.AaLarge : Level.Low;

    /// The grade's words: "AAA", "AA", "AA 큰 글자", "낮음".
    public static string Label(double ratio) => Of(ratio) switch
    {
        Level.Aaa => "AAA",
        Level.Aa => "AA",
        Level.AaLarge => Tr("AA 큰 글자", "AA large text"),
        _ => Tr("낮음", "Low"),
    };
}
