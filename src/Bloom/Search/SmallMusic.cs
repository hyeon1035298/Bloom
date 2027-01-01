using System;
using System.Globalization;

namespace Bloom.Search;

/// 설정 > 도구 > 미니 플레이어 > 작은 음악 파일 숨기기: below which size a file is left out of file search's 음악.
internal static class SmallMusic
{
    public const int Off = 0;

    /// The sizes to choose from, in MB.
    public static readonly int[] Sizes = { Off, 1, 2, 5, 10 };

    /// The setting's value, or off when it is none of the sizes.
    public static int Of(int mb) => Array.IndexOf(Sizes, mb) >= 0 ? mb : Off;

    /// What a filter ends with to leave them out, empty when off. In bytes: Everything rounds a file's size to whole
    /// units when it is asked for 2mb, which lets files just below it through.
    public static string Term(int mb) =>
        Of(mb) is var least && least == Off ? "" : " size:>=" + ((long)least << 20).ToString(CultureInfo.InvariantCulture);
}
