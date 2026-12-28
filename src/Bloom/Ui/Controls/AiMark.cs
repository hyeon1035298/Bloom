using System;
using System.Windows;
using Bloom.Ai;

namespace Bloom.Ui;

/// Which AI something belongs to, told at a glance: its company's mark in the AI's own colour (Palette.Brand), bare or on
/// the icon tile of a row. Everything that stands for an AI uses it: a conversation, a model, a usage card. An AI with no
/// mark of its own shows the four-point star in the accent.
internal static class AiMark
{
    /// The mark's size on a row's tile and in a chip.
    public const double Size = 14;

    /// Whose model it is, by its id: "claude", "chatgpt" or "gemini"; null for another company's. The model's own name
    /// decides where many companies' models come through one place (T3, omp, an API).
    public static string? KindOf(string? model)
    {
        if (string.IsNullOrEmpty(model)) return null;
        if (AiModels.Provider(model) is "claude" or "chatgpt") return AiModels.Provider(model);
        bool Named(string word) => model.Contains(word, StringComparison.OrdinalIgnoreCase);
        return Named("claude") ? "claude" : Named("gpt") ? "chatgpt" : Named("gemini") ? "gemini" : null;
    }

    /// The bare mark of an AI (its kind, as KindOf gives it).
    public static FrameworkElement Of(string? kind, double size = Size) =>
        (kind is { Length: > 0 } ? UsageLogo.Of(OfficialLogos.For(kind), size) : null) ?? Theme.Sparkle(size, Theme.P.Accent);

    /// Whose tool runs a job, by the name it is shown by ("Claude Code", "Codex"), as KindOf says it of a model.
    public static string? KindOfTool(string? tool) => tool?.Contains("codex", StringComparison.OrdinalIgnoreCase) == true ? "chatgpt" : KindOf(tool);

    /// The mark on a row's icon tile. `picked`: a logo the user chose for the account (UsageIcons.Shown), shown instead.
    /// `glyph`: the mark's size, where it is not that of every tile so large.
    public static FrameworkElement Tile(string? kind, double size = Icons.RowTile, string? picked = null, double? glyph = null)
    {
        double wide = glyph ?? Icons.TileGlyph(size);
        if (UsageLogo.Of(picked, wide) is { } own) return Icons.OnTile(own, size);
        return Icons.OnTile(Of(kind, wide), size);
    }
}
