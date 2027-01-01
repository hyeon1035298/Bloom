using System;
using System.Globalization;

namespace Bloom.Ui;

/// One thing to put right on a letter: how, by how much (pixels to the right or down; for Size the scale, 1 = as it is),
/// the letter it is named by and the report's verdict on it (empty for one entered by hand).
internal sealed record TypeQaFix(TypeQaFixKind Kind, int Index, string Letter, double Amount, string Verdict)
{
    public bool ByHand => Verdict.Length == 0;

    /// "71px 왼쪽으로".
    public string Words => Kind switch
    {
        TypeQaFixKind.Size => Amount > 1 ? Tr($"{Percent}로 키우기", $"Scale up to {Percent}") : Tr($"{Percent}로 줄이기", $"Scale down to {Percent}"),
        TypeQaFixKind.Level => Amount > 0 ? Tr($"{Pixels}px 내리기", $"Lower by {Pixels} px") : Tr($"{Pixels}px 올리기", $"Raise by {Pixels} px"),
        _ => Amount > 0 ? Tr($"{Pixels}px 오른쪽으로", $"{Pixels} px to the right") : Tr($"{Pixels}px 왼쪽으로", $"{Pixels} px to the left"),
    };

    /// "71px", for the end of the letter's row.
    public string Short => Kind == TypeQaFixKind.Size ? Percent : Pixels + "px";

    /// "71 왼쪽으로", over the letter on the canvas.
    public string Mark => Kind switch
    {
        TypeQaFixKind.Size => Percent,
        TypeQaFixKind.Level => Amount > 0 ? Tr($"{Pixels} 아래로", $"{Pixels} down") : Tr($"{Pixels} 위로", $"{Pixels} up"),
        _ => Amount > 0 ? Tr($"{Pixels} 오른쪽으로", $"{Pixels} to the right") : Tr($"{Pixels} 왼쪽으로", $"{Pixels} to the left"),
    };

    private string Pixels => Whole(Math.Abs(Amount));

    private string Percent => (Amount * 100).ToString("0.#", CultureInfo.InvariantCulture) + "%";

    /// Pixels as they are shown: whole ones, and tenths only under ten.
    public static string Whole(double pixels) => pixels.ToString(Math.Abs(pixels) < 10 ? "0.#" : "0", CultureInfo.InvariantCulture);
}
