using System.Collections.Generic;

namespace Bloom.Ui;

/// Which round of a type-qa session is its result: the one with the fewest 수정 (the original measurement is round 0
/// and takes part, so corrections that help nothing leave the picture as it was); on a tie the earlier one. A round
/// that has no report (null) never is.
internal static class TypeQaRounds
{
    /// The index into `fixes` (수정 per round, null = no report), or -1 when no round has a report.
    public static int Best(IReadOnlyList<int?> fixes)
    {
        int best = -1;
        for (int i = 0; i < fixes.Count; i++)
            if (fixes[i] is { } n && (best < 0 || n < fixes[best]!.Value)) best = i;
        return best;
    }

    /// The folder name of round `n` under the session's rounds\ (r00 = the original measurement).
    public static string Name(int n) => "r" + n.ToString("00", System.Globalization.CultureInfo.InvariantCulture);

    /// Round `n` on screen: the original, or the nth correction.
    public static string Label(int n) => n == 0 ? Tr("원본", "Original") : Tr($"보정 {n}", $"Correction {n}");
}
