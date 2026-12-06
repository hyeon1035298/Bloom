using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.Lab;

/// The two questions Image to Prompt asks its AI: the first reading of the reference (what is measured goes in with the
/// pictures) and a revision of the prompts by the user's words. Each is one LabAi call whose answer is JSON.
internal static class ImagePromptAi
{
    public const string AnalyzePrompt = "image-prompt", RevisePrompt = "image-prompt-revise", DrawPrompt = "image-prompt-draw";

    /// The language the labels and the reply are written in: the interface's.
    public static string Language => Lang.Code switch
    {
        "ko" => "Korean",
        "ja" => "Japanese",
        "zh" => "Simplified Chinese",
        _ => "English",
    };

    /// → the answer, or (null, error); (null, null) when cancelled. `grid`: the reference with its 10 % grid.
    public static async Task<(PromptAnswer? answer, string? error)> Analyze(LabAiChoice ai, string reference, string grid, ReferenceMeasure? measure, string? example, bool character, CancellationToken ct)
    {
        var (text, error) = await LabAi.Ask(LabPrompts.Get(AnalyzePrompt), AnalyzeText(measure, example, character), new[] { reference, grid }, ai, ct);
        return Read(text, error);
    }

    /// → the revised prompts with the AI's short reply, or (null, error); (null, null) when cancelled. `attached`: pictures
    /// the user sent along with the words.
    public static async Task<(PromptAnswer? answer, string? error)> Revise(LabAiChoice ai, ImagePromptDoc doc, string request, string reference, IReadOnlyList<string> attached, CancellationToken ct)
    {
        var (text, error) = await LabAi.Ask(LabPrompts.Get(RevisePrompt), ReviseText(doc, request), attached.Prepend(reference).ToList(), ai, ct);
        return Read(text, error);
    }

    /// The user text of the first question: what the pictures are, the measured colours, the example and the character.
    public static string AnalyzeText(ReferenceMeasure? measure, string? example, bool character)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Picture 1 is the reference. Picture 2 is the same picture with a 10 % grid (marks 10 to 90 along the top and the left edge).");
        if (measure is { Palette.Count: > 0 })
        {
            sb.Append($"Measured on the reference ({measure.Width} x {measure.Height} px), share of the picture: ");
            sb.AppendLine(string.Join(", ", measure.Palette.Select(c => $"{c.Hex} {c.Share.ToString("P0", CultureInfo.InvariantCulture).Replace(" ", "")}")));
        }
        sb.AppendLine(character ? "A character picture will be attached when the picture is drawn: L5 is `the attached character`." : "There is no character picture: L5 is an empty string.");
        if (!string.IsNullOrWhiteSpace(example)) sb.AppendLine().AppendLine("The user's example prompt (find its rules and follow them):").AppendLine(example.Trim());
        sb.AppendLine().Append("Write `title` and the layer `name` labels in ").Append(Language).Append('.');
        return sb.ToString();
    }

    /// The user text of a revision: the current prompts as JSON and the request.
    public static string ReviseText(ImagePromptDoc doc, string request)
    {
        var current = new { oneLine = doc.OneLine, layers = doc.Layers.Select(l => new { id = l.Id, name = l.Name, prompt = l.Prompt }) };
        return "The first picture is the reference.\n\nCurrent prompts:\n" + JsonSerializer.Serialize(current, Json.Options)
            + "\n\nRequest:\n" + request.Trim() + "\n\nWrite `reply` and the layer `name` labels in " + Language + ".";
    }

    private static (PromptAnswer? answer, string? error) Read(string? text, string? error)
    {
        if (text is null) return (null, error);
        var (answer, problem) = PromptAnswerParser.Parse(text);
        if (answer is not null) return (answer, null);
        Log.Write($"image prompt: unreadable answer ({problem}), {text.Length} chars");
        return (null, Tr("AI의 답을 읽지 못했습니다. 다시 시도하세요.", "Could not read the AI's answer. Please try again."));
    }
}
