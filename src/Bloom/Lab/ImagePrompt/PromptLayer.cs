using System;
using System.Text.RegularExpressions;

namespace Bloom.Lab;

/// One layer of a layered prompt: its slot (L0 the backmost … L8 the frontmost), a short label for people and the words
/// for the image model. An empty `Prompt` is a slot with nothing in it. `Box`: about where it lies on the picture; null
/// when the AI did not say.
internal sealed partial record PromptLayer(string Id, string Name, string Prompt, LayerBox? Box = null)
{
    [GeneratedRegex("#[0-9a-fA-F]{6}(?![0-9a-fA-F])")]
    private static partial Regex HexCode();

    /// The layer's colour: the first "#RRGGBB" its prompt names, in capitals; null when it names none.
    public string? Hex() => HexCode().Match(Prompt) is { Success: true } m ? m.Value.ToUpperInvariant() : null;

    /// The layer in `hex`: in place of the first colour its prompt names, or after its words when it names none.
    public PromptLayer WithHex(string hex) => this with
    {
        Prompt = HexCode().IsMatch(Prompt) ? HexCode().Replace(Prompt, hex, 1) : Prompt.Length > 0 ? $"{Prompt}, {hex}" : hex,
    };
}
