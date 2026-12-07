using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Ai;
using Bloom.Core;

namespace Bloom.Lab;

/// One question to the user's AI for a lab experiment: pictures and text in, one answer out, no tools, nothing kept. The
/// same four ways OneShot has (Claude Code, Codex, omp, an API model) with the pictures attached and no clip of the text.
/// There is no time limit: a strong model writing a long file takes many minutes, and 실험 채팅 shows the call live, so
/// only the user's 중지 ends it. With a step, what the AI thinks and writes goes to it as it comes (Claude, an API model)
/// or what it is doing (ChatGPT; omp says nothing until its answer), and the step ends with the call. Every call counts
/// against the user's plan.
internal static class LabAi
{
    /// A system prompt longer than this goes to the CLI in a file: a command line holds about 32,000 characters in all.
    public const int InlineSystemMax = 12000;

    /// The longest omp command line (its system prompt is an argument, there is no file form).
    public const int OmpArgumentsMax = 30000;

    /// → (answer, null) or (null, error); (null, null) when cancelled. `images`: picture files (others and missing ones are
    /// skipped). `step`: the 실험 채팅 step the call shows in (it ends with the call).
    public static async Task<(string? text, string? error)> Ask(string system, string text, IReadOnlyList<string> images, LabAiChoice ai, CancellationToken ct, LabStep? step = null)
    {
        string? answer = null, error = null;
        try
        {
            (answer, error) = await Answer(system, text, images, ai, step, ct);
            return (answer, error);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            error = Tr("AI 응답을 받지 못했습니다. 다시 시도하세요.", "Couldn't reach the AI. Please try again.");
            throw;
        }
        finally
        {
            if (step is not null) End(step, answer, error, ct);
        }
    }

    /// A step ends as its call did: stopped when cancelled, failed with the error, or done with the answer.
    public static void End(LabStep step, string? answer, string? error, CancellationToken ct)
    {
        if (ct.IsCancellationRequested || (answer is null && error is null)) step.End(LabStatus.Stopped);
        else if (error is not null) step.End(LabStatus.Failed, error);
        else step.End(LabStatus.Done, answer: answer);
    }

    private static async Task<(string? text, string? error)> Answer(string system, string text, IReadOnlyList<string> images, LabAiChoice ai, LabStep? step, CancellationToken ct)
    {
        if (Demo.On) return (null, Tr("녹화 모드에서는 실험실을 쓸 수 없습니다", "Design Lab is not available in recording mode"));
        var pictures = images.Where(p => File.Exists(p) && Chats.ImageType(p) is not null).ToList();
        text = text.Trim();
        if (text.Length == 0 && pictures.Count == 0) return ("", null);
        string? accountHome = AiAccounts.ChatHome(ai.Provider);
        return ai.Provider switch
        {
            "api" => await Api(system, text, pictures, ai, step, ct),
            "omp" => await Omp(system, text, pictures, ai, ct),
            "chatgpt" => await Codex(system, text, pictures, ai, accountHome, step, ct),
            _ => await Claude(system, text, pictures, ai, accountHome, step, ct),
        };
    }

    private static async Task<(string? text, string? error)> Api(string system, string text, List<string> pictures, LabAiChoice ai, LabStep? step, CancellationToken ct)
    {
        var (answer, error) = await ApiClient.AskAsync(ai.Model, ai.Effort, system, text, ct, pictures, p => step?.Text(p), p => step?.Thinking(p), untimed: true);
        return ct.IsCancellationRequested ? (null, null) : (answer, error);
    }

    private static async Task<(string? text, string? error)> Claude(string system, string text, List<string> pictures, LabAiChoice ai, string? accountHome, LabStep? step, CancellationToken ct)
    {
        string? cli = ClaudeSession.FindCli(Settings.Current.ClaudePath);
        if (cli is null) return (null, AiErrors.ClaudeMissing);
        string? systemFile = null;
        try
        {
            var args = OneShot.ClaudeArgs(ClaudeCatalog.CliModel(ai.Model, accountHome), ai.Effort, system, false, streamJson: true);
            if (step is not null) args.Add("--include-partial-messages"); // the answer's pieces as they are written
            if (system.Length > InlineSystemMax)
            {
                systemFile = Path.Combine(OneShot.WorkDir(), "lab-" + Guid.NewGuid().ToString("N") + ".md");
                await File.WriteAllTextAsync(systemFile, system, ct);
                UseSystemFile(args, systemFile);
            }
            var psi = OneShot.Psi(cli);
            AiAccounts.UseHome(psi, "claude", accountHome);
            foreach (string a in args) psi.ArgumentList.Add(a);
            string input = await Task.Run(() => LabStreamJson.UserLine(text, pictures), ct) + "\n";
            var (code, output, error) = await OneShot.RunCli(psi, input, ct, Timeout.InfiniteTimeSpan, line: step is null ? null : line => Feed(line, step));
            if (ct.IsCancellationRequested) return (null, null);
            var (answer, failed) = LabStreamJson.Result(output);
            if (failed) return (null, AiErrors.Friendly(answer ?? error, false));
            if (code != 0 || answer is not { Length: > 0 }) return (null, OneShot.Tail(error, output, Tr("Claude의 응답이 없습니다. 다시 시도하세요.", "No response from Claude. Please try again.")));
            return (answer.Trim(), null);
        }
        finally
        {
            TryDelete(systemFile);
        }
    }

    /// One line of Claude's output into the step: a piece of its thinking or its text.
    private static void Feed(string line, LabStep step)
    {
        if (LabStreamJson.Piece(line) is not { } piece) return;
        if (piece.thinking) step.Thinking(piece.text);
        else step.Text(piece.text);
    }

    /// `--system-prompt <text>` becomes `--system-prompt-file <path>`.
    public static void UseSystemFile(List<string> args, string file)
    {
        int at = args.IndexOf("--system-prompt");
        if (at < 0 || at + 1 >= args.Count) return;
        args[at] = "--system-prompt-file";
        args[at + 1] = file;
    }

    private static async Task<(string? text, string? error)> Codex(string system, string text, List<string> pictures, LabAiChoice ai, string? accountHome, LabStep? step, CancellationToken ct)
    {
        string? exe = CodexSession.FindCli(Settings.Current.CodexPath);
        if (exe is null) return (null, AiErrors.CodexMissing);
        string cwd = OneShot.WorkDir();
        string instructions = Path.Combine(cwd, "lab-" + Guid.NewGuid().ToString("N") + ".md");
        try
        {
            await File.WriteAllTextAsync(instructions, system, ct);
            var psi = OneShot.Psi(exe);
            AiAccounts.UseHome(psi, "chatgpt", accountHome);
            _ = CodexAuth.Unsaved(accountHome); // tokens the light way refreshed go in first
            foreach (string a in OneShot.CodexArgs(cwd, instructions, ai.Model, ai.Effort, false, pictures)) psi.ArgumentList.Add(a);
            var (code, output, error) = await OneShot.RunCli(psi, text, ct, Timeout.InfiniteTimeSpan, line: step is null ? null : line => CodexFeed(line, step));
            if (ct.IsCancellationRequested) return (null, null);
            var (answer, failure) = OneShot.CodexResult(output);
            if (answer is { Length: > 0 }) return (answer.Trim(), null);
            if (failure is not null) return (null, AiErrors.Friendly(failure, true));
            return (null, OneShot.Tail(error, "", code == 0 ? Tr("ChatGPT의 응답이 없습니다. 다시 시도하세요.", "No response from ChatGPT. Please try again.") : Tr("Codex 응답 실패 · 다시 시도하세요", "Codex response failed · Please try again"), true));
        }
        finally
        {
            TryDelete(instructions);
        }
    }

    /// One line of `codex exec --json` into the step: what ChatGPT is doing.
    public static void CodexFeed(string line, LabStep step)
    {
        if (CodexStatus(line) is { } words) step.Status(words);
    }

    /// What a `codex exec --json` line says ChatGPT has started on (thinking, writing, a tool), else null.
    public static string? CodexStatus(string line)
    {
        if (!line.Contains("\"item.started\"", StringComparison.Ordinal)) return null;
        try
        {
            using var doc = JsonDocument.Parse(line);
            if (!doc.RootElement.TryGetProperty("item", out var item) || !item.TryGetProperty("type", out var type)) return null;
            return type.GetString() switch
            {
                "reasoning" => LabStep.ThinkingNow,
                "agent_message" => LabStep.WritingNow,
                null => null,
                _ => LabStep.UsingTools,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static async Task<(string? text, string? error)> Omp(string system, string text, List<string> pictures, LabAiChoice ai, CancellationToken ct)
    {
        string? exe = OmpCli.FindCli();
        if (exe is null) return (null, AiErrors.OmpMissing);
        var psi = OmpCli.Psi(exe);
        var args = OmpCli.OneShotArgs(AiModels.OmpSlug(ai.Model) ?? ai.Model, ai.Effort, system);
        args.AddRange(pictures.Select(p => "@" + p)); // omp attaches a file named with a leading @
        if (args.Sum(a => a.Length + 1) > OmpArgumentsMax) return (null, Tr("지침이 너무 길어 omp로 보낼 수 없습니다. 다른 AI를 고르세요.", "The instructions are too long for omp. Pick another AI."));
        foreach (string a in args) psi.ArgumentList.Add(a);
        var (code, output, error) = await OneShot.RunCli(psi, text, ct, Timeout.InfiniteTimeSpan);
        if (ct.IsCancellationRequested) return (null, null);
        if (code != 0 || output.Trim().Length == 0) return (null, OneShot.OmpTail(error, output));
        return (output.Trim(), null);
    }

    private static void TryDelete(string? file)
    {
        if (file is null) return;
        try
        {
            File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("lab ai cleanup", e);
        }
    }
}
