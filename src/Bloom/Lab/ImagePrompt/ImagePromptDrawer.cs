using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Ai;
using Bloom.Core;

namespace Bloom.Lab;

/// "이 프롬프트로 그리기": a picture from the prompts. ChatGPT draws with Codex's image tool (CodexImage); Claude writes an
/// HTML or SVG drawing that the headless browser renders, and with a 반복 횟수 above one looks at its render beside the
/// reference and corrects it. Each picture is kept under rounds\rNN\ and listed in the session as a LabResult named rNN.
/// Both return an error message, or null when done or cancelled (the caller knows which: it holds the token).
internal static partial class ImagePromptDrawer
{
    public const string ChatGptNote = "ChatGPT", ClaudeNote = "Claude";

    /// The longest side of the page Claude draws, in CSS px.
    private const int LongSide = 1000;

    private const string PicturePrefix = "r";

    [GeneratedRegex(@"^r\d+$")]
    private static partial Regex PictureName();

    /// Why `engine` ("chatgpt" | "claude") cannot draw on this PC now, or null when it can.
    public static string? WhyNot(string engine)
    {
        if (engine == "chatgpt") return CodexImage.Available ? null : Tr("ChatGPT 계정이 연결되어 있지 않아 그릴 수 없음", "No ChatGPT account is connected, so it cannot draw");
        if (ClaudeSession.FindCli(Settings.Current.ClaudePath) is null) return Tr("Claude Code가 없어 그릴 수 없음", "Claude Code is not installed, so it cannot draw");
        return HeadlessBrowser.Available ? null : Tr("Edge나 Chrome이 없어 그릴 수 없음", "Edge or Chrome is needed to draw");
    }

    /// A result of the session that is a drawn picture (not the prompts or the grid copy).
    public static bool IsPicture(LabResult r) => PictureName().IsMatch(r.Name);

    public static string NameOf(int n) => PicturePrefix + n.ToString("00", CultureInfo.InvariantCulture);

    /// The number the next picture takes.
    public static int NextNumber(LabSession s) => s.Results.Count(IsPicture) + 1;

    /// The page Claude draws on: the reference's proportions, its longest side `LongSide`.
    public static (int w, int h) Canvas(int refWidth, int refHeight)
    {
        if (refWidth <= 0 || refHeight <= 0) return (LongSide, LongSide);
        double k = (double)LongSide / Math.Max(refWidth, refHeight);
        return (Math.Max(1, (int)Math.Round(refWidth * k)), Math.Max(1, (int)Math.Round(refHeight * k)));
    }

    /// One picture by ChatGPT. `character`: the character picture when there is one, which the picture should use.
    public static async Task<string?> WithChatGpt(LabSession s, string prompt, string? character, Action<LabResult> added, CancellationToken ct)
    {
        int n = NextNumber(s);
        string dir = RoundFolder(s, n);
        var (png, error) = await CodexImage.Generate(prompt, character, dir, ct);
        if (png is null) return error;
        Add(s, n, png, ChatGptNote, added);
        return null;
    }

    /// `rounds` pictures by Claude: the first from the prompt, each next one a correction of the one before after looking
    /// at it beside the reference. The AI is the session's when that is Claude, else Claude's default.
    public static async Task<string?> WithClaude(LabSession s, ImagePromptDoc doc, string prompt, string reference, int rounds, Action<LabResult> added, CancellationToken ct)
    {
        var ai = s.Ai.Provider == "claude" ? s.Ai : new LabAiChoice("claude", LabAiChoice.ClaudeModel, AiModels.Fit(LabAiChoice.ClaudeModel, LabAiChoice.Level));
        var (w, h) = Canvas(doc.Width, doc.Height);
        string system = LabPrompts.Get(ImagePromptAi.DrawPrompt);
        string? html = null, lastPng = null;
        for (int i = 0; i < Math.Max(1, rounds); i++)
        {
            var (answer, error) = html is null
                ? await LabAi.Ask(system, FirstText(w, h, prompt, doc), Array.Empty<string>(), ai, ct)
                : await LabAi.Ask(system, FixText(w, h, prompt, html), new[] { reference, lastPng! }, ai, ct);
            if (answer is null) return error;
            string? page = HtmlAnswer.Extract(answer);
            if (page is null) return Tr("AI가 그림 코드를 주지 않았습니다. 다시 시도하세요.", "The AI did not give drawing code. Please try again.");
            int n = NextNumber(s);
            string dir = RoundFolder(s, n);
            string file = Path.Combine(dir, "drawing.html"), png = Path.Combine(dir, "drawing.png");
            try
            {
                await File.WriteAllTextAsync(file, HtmlAnswer.WithCharset(page), ct);
                await HeadlessBrowser.RenderHtml(file, w, h, 1, png, ct);
            }
            catch (OperationCanceledException)
            {
                return null;
            }
            catch (Exception e) when (e is BrowserException or IOException)
            {
                return e.Message;
            }
            Add(s, n, png, ClaudeNote, added);
            html = page;
            lastPng = png;
        }
        return null;
    }

    private static string RoundFolder(LabSession s, int n)
    {
        string dir = Path.Combine(s.Folder, LabStore.RoundsDir, NameOf(n));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void Add(LabSession s, int n, string png, string note, Action<LabResult> added)
    {
        var result = new LabResult(NameOf(n), Path.GetRelativePath(s.Folder, png), n, note);
        s.Results.Add(result);
        added(result);
    }

    private static string FirstText(int w, int h, string prompt, ImagePromptDoc doc)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Canvas: {w} x {h} CSS px.").AppendLine().AppendLine("Prompt to draw from:").AppendLine(prompt);
        if (doc.Palette.Count > 0) sb.AppendLine().Append("Colours measured on the reference: ").Append(string.Join(", ", doc.Palette.Select(c => c.Hex)));
        return sb.ToString();
    }

    private static string FixText(int w, int h, string prompt, string html) =>
        $"Picture 1 is the reference, picture 2 is your last render of the document below. Canvas: {w} x {h} CSS px.\n\nPrompt:\n{prompt}\n\nYour last document:\n```html\n{html}\n```";
}
