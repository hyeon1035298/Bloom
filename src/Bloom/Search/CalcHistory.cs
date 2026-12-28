using System;
using System.Collections.Generic;

namespace Bloom.Search;

/// Answers explicitly copied from the launcher or the tool. Never keep a line just because it was typed.
internal static class CalcHistory
{
    private const int Limit = 20;
    private static readonly List<CalcAnswer> lines = [];
    public static IReadOnlyList<CalcAnswer> Lines => lines;
    public static event Action? Changed;

    public static bool Copy(CalcAnswer answer, string? formatted = null)
    {
        if (answer.Copy.Length == 0 || !Launch.Copy(formatted ?? answer.Copy)) return false;
        lines.RemoveAll(a => a.Expr == answer.Expr && a.Copy == answer.Copy);
        lines.Insert(0, answer);
        if (lines.Count > Limit) lines.RemoveAt(Limit);
        Changed?.Invoke();
        return true;
    }

    public static void Clear()
    {
        lines.Clear();
        Changed?.Invoke();
    }
}
