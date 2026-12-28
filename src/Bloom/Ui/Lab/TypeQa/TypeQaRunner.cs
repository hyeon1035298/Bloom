using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Core;
using Bloom.Lab;

namespace Bloom.Ui;

/// Runs a type-qa session: the engine measures the input (round 0); for a hand-drawn glyph picture with 수정 left, each
/// correction round cuts the best picture so far into glyphs, asks the session's AI for moves, has the engine redraw the
/// picture with them and measures it again with the same arguments. The engine's checks and wording are untouched;
/// the session records every round (TypeQaSessionState) and its result is the round with the fewest 수정.
internal sealed class TypeQaRunner
{
    /// The AI's instructions (Assets\Lab\type-qa.md).
    public const string PromptName = "type-qa";

    /// In a round's folder: the glyphs of the picture it moved (pieces), its own glyphs when a follow-up moves it (glyphs),
    /// its report and its picture.
    private const string PiecesDir = "pieces", OwnPiecesDir = "glyphs", ReportDir = "report", AfterPng = "after.png";

    private readonly LabSession session;
    private readonly Action<string> status;

    /// 작업 기록: each measuring and each AI call a step, each correction round under its 보정 mark.
    private readonly LabChat chat;
    private TypeQaQuestions? questions;

    /// `status`: a short line for what is under way (on the caller's context).
    public TypeQaRunner(LabSession session, Action<string> status)
    {
        this.session = session;
        this.status = status;
        chat = LabChat.Of(session);
    }

    /// Measures the input and runs the correction rounds Session.Rounds asks for. Null when done, else what to show (the
    /// engine's own words for an input it refused). Throws OperationCanceledException when stopped.
    public async Task<string?> Run(CancellationToken ct)
    {
        string mode = TypeQaSessionState.Mode(session);
        var files = TypeQaSessionState.Files(session);
        chat.NewRun();
        status(Tr("재는 중", "Measuring"));
        var measuring = chat.Begin(Tr("측정", "Measure"));
        var run = await TypeQaEngine.Run(await Args(mode, files, ct), Path.Combine(TypeQaSessionState.RoundDir(session, 0), ReportDir), ct);
        if (!run.Ok || run.Report is null) return Failed(measuring, Refused(run));
        TypeQaSessionState.AddRound(session, 0, -1, run.Report, files[0]);
        measuring.End(LabStatus.Done, note: Fixes(0));
        if (!await Corrects(ct)) return null;
        for (int n = 1; n <= session.Rounds; n++)
        {
            if (TypeQaSessionState.Rounds(session) is var rounds && rounds[TypeQaSessionState.Best(rounds)].Parsed.Fixes == 0) break;
            string? stop = await Round(n, null, ct);
            if (stop is not null) return stop;
        }
        return null;
    }

    /// Whether this session's rounds move glyphs: a glyph picture drawn by hand (not set in a font).
    public async Task<bool> Corrects(CancellationToken ct)
    {
        if (TypeQaSessionState.Mode(session) != TypeQaMode.Glyphs) return false;
        var q = await Questions(TypeQaMode.Glyphs, ct);
        return TypeQaSessionState.Answers(session).TryGetValue(TypeQaArgs.Made, out string? made) && q.Lettering.Contains(made, StringComparer.Ordinal);
    }

    /// One correction round numbered `n` from the picture of round `start` (null: the best round so far): `moves` given (a
    /// follow-up's, or what the user ticked), or asked of the AI. Null when it was measured, else why it stopped.
    public async Task<string?> Round(int n, IReadOnlyList<TypeQaMove>? moves, CancellationToken ct, int? start = null)
    {
        var rounds = TypeQaSessionState.Rounds(session);
        if (rounds.Count == 0) return Tr("잰 결과가 없습니다", "Nothing measured yet");
        var from = rounds.FirstOrDefault(r => r.Number == start) ?? rounds[TypeQaSessionState.Best(rounds)];
        string dir = TypeQaSessionState.RoundDir(session, n);
        chat.Mark(Tr($"보정 {n}", $"Correction {n}"));
        status(Tr($"보정 {n}, 글자를 나누는 중", $"Correction {n}, splitting glyphs"));
        var source = TypeQaRun.Read(TypeQaRun.Done, "", "", Path.GetDirectoryName(from.Report)!);
        var pieces = await TypeQaEngine.Pieces(source, Path.Combine(dir, PiecesDir), ct);
        if (moves is null)
        {
            status(Tr($"보정 {n}, AI에게 묻는 중", $"Correction {n}, asking the AI"));
            string summary = await File.ReadAllTextAsync(Path.Combine(Path.GetDirectoryName(from.Report)!, TypeQaRun.SummaryFile), ct);
            var (answer, error) = await LabAi.Ask(LabPrompts.Get(PromptName), Prompt(pieces, summary, null), [from.Picture], session.Ai, ct, chat.Begin(Tr("옮길 글자 고르기", "Choose letters"), session.Ai));
            ct.ThrowIfCancellationRequested();
            if (error is not null) return error;
            moves = TypeQaMoves.Parse(answer, pieces.Pieces);
        }
        if (moves.Count == 0) return Tr($"보정 {n}에서 AI가 옮길 글자를 주지 않았습니다. 다시 시도하세요.", $"In correction {n}, the AI suggested no glyphs to move. Please try again.");
        status(Tr($"보정 {n}, 글자를 옮겨 그리는 중", $"Correction {n}, redrawing"));
        var measuring = chat.Begin(Tr("옮기고 다시 측정하기", "Move and measure"));
        string after = await TypeQaEngine.Place(pieces, TypeQaMoves.ToJson(moves), Path.Combine(dir, AfterPng), ct);
        status(Tr($"보정 {n}, 다시 재는 중", $"Correction {n}, measuring again"));
        var files = TypeQaSessionState.Files(session);
        files[0] = after;
        var run = await TypeQaEngine.Run(await Args(TypeQaMode.Glyphs, files, ct), Path.Combine(dir, ReportDir), ct);
        if (!run.Ok || run.Report is null) return Failed(measuring, Tr($"보정 {n}에서 마치지 못했습니다. {Refused(run)}", $"Correction {n} did not finish. {Refused(run)}"));
        TypeQaSessionState.AddRound(session, n, from.Number, run.Report, after);
        measuring.End(LabStatus.Done, note: Fixes(n));
        return null;
    }

    /// A measuring step that ended without a report → `why`, which it shows.
    private static string Failed(LabStep step, string why)
    {
        step.End(LabStatus.Failed, why);
        return why;
    }

    /// "수정 3": what round `n` left to fix, for its step, in the result panel's words.
    private string? Fixes(int n) => TypeQaSessionState.Rounds(session).FirstOrDefault(r => r.Number == n) is { } round
        ? $"{TypeQaVerdict.Name(TypeQaVerdict.Fix)} {round.Parsed.Fixes}"
        : null;

    /// A follow-up's question for the AI about the result round: the report and the glyphs, the user's words last.
    /// `pieces`: the result round's glyphs when the session moves glyphs (Pieces), else null.
    public async Task<(string? text, string? error)> Ask(TypeQaRound result, TypeQaPieces? pieces, string question, IReadOnlyList<string> files, CancellationToken ct)
    {
        string summary = await File.ReadAllTextAsync(Path.Combine(Path.GetDirectoryName(result.Report)!, TypeQaRun.SummaryFile), ct);
        var images = new List<string> { result.Picture };
        images.AddRange(files);
        return await LabAi.Ask(LabPrompts.Get(PromptName), Prompt(pieces, summary, question), images, session.Ai, ct, chat.Begin(Tr("답하기", "Answer"), session.Ai));
    }

    /// The glyphs of the result round as the follow-up's moves read them (null when the session moves none).
    public async Task<TypeQaPieces?> Pieces(TypeQaRound result, CancellationToken ct) => await Corrects(ct)
        ? await TypeQaEngine.Pieces(TypeQaRun.Read(TypeQaRun.Done, "", "", Path.GetDirectoryName(result.Report)!), Path.Combine(TypeQaSessionState.RoundDir(session, result.Number), OwnPiecesDir), ct)
        : null;

    /// The letters of a round's picture, for the screen: as they were cut before (for a follow-up, or for the correction
    /// that moved them), else cut now. Null for a session that measures no single picture, or when they can't be cut.
    public async Task<TypeQaPieces?> Letters(TypeQaRound round, CancellationToken ct)
    {
        if (TypeQaSessionState.Mode(session) != TypeQaMode.Glyphs) return null;
        string own = Path.Combine(TypeQaSessionState.RoundDir(session, round.Number), OwnPiecesDir);
        var cut = TypeQaSessionState.Rounds(session).Where(r => r.From == round.Number)
            .Select(r => Path.Combine(TypeQaSessionState.RoundDir(session, r.Number), PiecesDir)).Prepend(own);
        foreach (string file in cut.Select(d => Path.Combine(d, TypeQaPieces.FileName)).Where(File.Exists))
            if (Read(file) is { } kept) return kept;
        if (!TypeQaEngine.Installed) return null;
        try
        {
            return await TypeQaEngine.Pieces(TypeQaRun.Read(TypeQaRun.Done, "", "", Path.GetDirectoryName(round.Report)!), own, ct);
        }
        catch (InvalidOperationException e)
        {
            Log.Error("type-qa letters", e);
            return null;
        }
    }

    private static TypeQaPieces? Read(string file)
    {
        try
        {
            return TypeQaPieces.Load(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null; // cut again
        }
    }

    /// The user text the AI reads: the pieces (compact), the summary as the tool wrote it and, for a follow-up, the question.
    internal static string Prompt(TypeQaPieces? pieces, string summary, string? question)
    {
        var sb = new StringBuilder();
        if (pieces is not null)
        {
            sb.Append("pieces:\n").Append(PiecesJson(pieces)).Append("\n\n");
        }
        sb.Append("summary.md:\n").Append(summary.Trim()).Append('\n');
        if (question is not null) sb.Append("\nThe user asks:\n").Append(question.Trim()).Append('\n');
        return sb.ToString();
    }

    /// The pieces the AI needs: index, character, line, box and the line heights under the glyph.
    internal static string PiecesJson(TypeQaPieces pieces) => JsonSerializer.Serialize(pieces.Pieces.Select(p => new Dictionary<string, object?>
    {
        ["index"] = p.Index,
        ["char"] = p.Char,
        ["line"] = p.Line,
        ["box"] = new[] { p.X0, p.Y0, p.X1, p.Y1 },
        ["baseline"] = p.Baseline,
        ["xheight"] = p.XHeight,
        ["cap"] = p.Cap,
    }), PromptJson);

    /// Glyph characters stay readable in the prompt (no \uXXXX escapes).
    private static readonly JsonSerializerOptions PromptJson = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// What the engine printed for a run it ended without a report (exit 2 and 3 print the sentence to show and the
    /// command to run again; 1 the error's last lines).
    internal static string Refused(TypeQaRun run)
    {
        string text = (run.Stdout.Trim().Length > 0 ? run.Stdout : run.Stderr).Trim();
        return text.Length > 0 ? text : Tr($"Type QA가 오류로 끝났습니다 (코드 {run.ExitCode})", $"Type QA ended with an error (code {run.ExitCode})");
    }

    private async Task<List<string>> Args(string mode, IReadOnlyList<string> files, CancellationToken ct)
    {
        var q = TypeQaMode.Asks(mode) ? await Questions(mode, ct) : null;
        return TypeQaArgs.Build(mode, q, TypeQaSessionState.Answers(session), files, TypeQaSessionState.TextPath(session));
    }

    private async Task<TypeQaQuestions> Questions(string mode, CancellationToken ct)
    {
        if (questions?.Mode == mode) return questions;
        return questions = await TypeQaEngine.Questions(mode, ct);
    }
}
