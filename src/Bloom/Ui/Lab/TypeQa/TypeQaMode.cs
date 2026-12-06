namespace Bloom.Ui;

/// The three ways into type-qa, named as its command line names them: one glyph picture, two versions of it, a font file.
internal static class TypeQaMode
{
    public const string Glyphs = "glyphs", Compare = "compare", Font = "font";

    /// How many input files the mode takes.
    public static int Files(string mode) => mode == Compare ? 2 : 1;

    /// Whether the mode asks the engine's fixed questions (a font file is measured without any).
    public static bool Asks(string mode) => mode != Font;
}
