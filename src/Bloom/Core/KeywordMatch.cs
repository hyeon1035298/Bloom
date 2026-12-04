using System;
using System.Collections.Generic;

namespace Bloom.Core;

/// Keywords typed before the words ("n 고양이"): the same keys in either input mode count, so "ㅜ 고양이" typed with the
/// Korean IME still on reaches "n", and "spdlqj" reaches "네이버". A keyword typed exactly wins over one that only
/// shares the keys.
internal static class KeywordMatch
{
    public static bool Same(string? a, string? b)
    {
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
        return string.Equals(a, b, StringComparison.OrdinalIgnoreCase) || Hangul.Keys(a) == Hangul.Keys(b);
    }

    public static T? Find<T>(IEnumerable<T> items, Func<T, string?> keyword, string typed) where T : class
    {
        T? keys = null;
        string? typedKeys = null; // the typed keyword's keys, made once (Same made them again for each item)
        foreach (var x in items)
        {
            string? k = keyword(x);
            if (string.Equals(k, typed, StringComparison.OrdinalIgnoreCase)) return x;
            // Same, but for the case-blind equality just ruled out
            if (keys is null && !string.IsNullOrEmpty(k) && !string.IsNullOrEmpty(typed) && Hangul.Keys(k) == (typedKeys ??= Hangul.Keys(typed))) keys = x;
        }
        return keys;
    }
}
