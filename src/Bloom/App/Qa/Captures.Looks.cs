using System;
using System.Linq;
using Bloom.Ui;

namespace Bloom.App;

/// The styles the picture sets draw, and the one the real glass is grabbed in, both narrowed from the environment so that
/// one style's pictures can be taken without waiting for the others'.
internal static partial class Captures
{
    /// The styles a set draws, in the settings' order: every one, or those BLOOM_QA_STYLE names ("default", "dew").
    private static readonly string[] DrawnStyles = StylesIn(Environment.GetEnvironmentVariable("BLOOM_QA_STYLE"));

    /// The same styles, each in the dark and then the light theme.
    private static readonly (string Style, string Theme)[] DrawnLooks = DrawnStyles.SelectMany(s => new[] { (s, "dark"), (s, "light") }).ToArray();

    /// The style of the grabs on real glass (BLOOM_QA_GLASS_WINDOWS=launcher and board): BLOOM_QA_GLASS_STYLE, 글래스
    /// without it.
    private static readonly string GlassStyle = Environment.GetEnvironmentVariable("BLOOM_QA_GLASS_STYLE") is { Length: > 0 } named ? UiStyle.Normalize(named) : UiStyle.GlassKey;

    private static string[] StylesIn(string? styles)
    {
        var asked = (styles ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var known = UiStyle.Keys.Where(asked.Contains).ToArray();
        return known.Length > 0 ? known : UiStyle.Keys;
    }
}
