using System;
using System.IO;
using System.Linq;

namespace Bloom.Lab;

/// The font files Type QA takes in its font slot.
internal static class TypeQaFonts
{
    public static readonly string[] Types = [".ttf", ".otf", ".ttc", ".woff", ".woff2"];

    public static bool IsFontName(string path) => Types.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
}
