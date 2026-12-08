using System;
using System.Collections.Generic;
using System.Text;

namespace Bloom.Ocr;

/// Turns a recognition model's output (for each step across the line, a probability for every character) into text:
/// greedy CTC, as RapidOCR's CTCLabelDecode does. The characters are the model's own, one per line in its ONNX
/// metadata (`character`); index 0 is the CTC blank and the last one a space, both added here as RapidOCR adds them.
internal sealed class CtcDecoder
{
    /// The metadata key holding the model's characters.
    public const string MetadataKey = "character";

    private readonly string[] characters;

    public CtcDecoder(IReadOnlyList<string> modelCharacters)
    {
        characters = new string[modelCharacters.Count + 2];
        characters[0] = ""; // blank
        for (int i = 0; i < modelCharacters.Count; i++) characters[i + 1] = modelCharacters[i];
        characters[^1] = " ";
    }

    /// The characters as the metadata holds them: Python's splitlines (only "\n" occurs in the models: checked), so
    /// a newline at the very end adds no empty character.
    public static CtcDecoder FromMetadata(string text)
    {
        var lines = new List<string>(text.Split('\n'));
        if (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        return new CtcDecoder(lines);
    }

    /// How many classes the model's output has per step (its characters, the blank and the space).
    public int Classes => characters.Length;

    /// One line: `probs` holds `steps` rows of Classes values. Repeats of the same class in a row count once, blanks
    /// none; the score is the mean probability of the characters kept (0 when none are).
    public (string text, float score) Decode(ReadOnlySpan<float> probs, int steps)
    {
        var sb = new StringBuilder();
        double sum = 0;
        int kept = 0, last = -1;
        int classes = characters.Length;
        for (int t = 0; t < steps; t++)
        {
            var row = probs.Slice(t * classes, classes);
            int best = 0;
            float max = row[0];
            for (int k = 1; k < classes; k++)
                if (row[k] > max)
                {
                    max = row[k];
                    best = k;
                }
            if (best != 0 && best != last)
            {
                sb.Append(characters[best]);
                sum += Math.Round(max, 5);
                kept++;
            }
            last = best;
        }
        return (sb.ToString(), kept == 0 ? 0 : (float)(sum / kept));
    }
}
