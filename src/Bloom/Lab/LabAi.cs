using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Ai;
using Bloom.Core;

namespace Bloom.Lab;

/// One question to the user's AI for a lab experiment: pictures and text in, one answer out, no tools, nothing kept. The
/// same four ways OneShot has (Claude Code, Codex, omp, an API model) with the pictures attached, a long time limit (a
/// strong model reading several pictures takes minutes) and no clip of the text. Every call counts against the user's plan.
internal static class LabAi
{
    /// A call longer than this is ended.
    public static readonly TimeSpan Limit = TimeSpan.FromMinutes(10);

    /// A system prompt longer than this goes to the CLI in a file: a command line holds about 32,000 characters in all.
    public const int InlineSystemMax = 12000;

    /// The longest omp command line (its system prompt is an argument, there is no file form).
    public const int OmpArgumentsMax = 30000;

    /// → (answer, null) or (null, error); (null, null) when cancelled. `images`: picture files (others and missing ones are
    /// skipped).
    public static async Task<(string? text, string? error)> Ask(string system, string text, IReadOnlyList<string> images, LabAiChoice ai, CancellationToken ct)
    {
        if (Demo.On) return (null, Tr("녹화 모드에서는 실험실을 쓸 수 없습니다", "The Design Lab is not available in recording mode"));
        var pictures = images.Where(p => File.Exists(p) && Chats.ImageType(p) is not null).ToList();
        text = text.Trim();
        if (text.Length == 0 && pictures.Count == 0) return ("", null);
        string? accountHome = AiAccounts.ChatHome(ai.Provider);
        return ai.Provider switch
        {
            "api" => await Api(system, text, pictures, ai, ct),
            "omp" => await Omp(system, text, pictures, ai, ct),
            "chatgpt" => await Codex(system, text, pictures, ai, accountHome, ct),
            _ => await Claude(system, text, pictures, ai, accountHome, ct),
        };
    }

    /// The error a call that ran out of time ends with.
    public static string TimedOut => Tr($"{(int)Limit.TotalMinutes}분 동안 응답 없음 · 다시 시도하세요", $"No response for {(int)Limit.TotalMinutes} minutes · Please try again");

    private static async Task<(string? text, string? error)> Api(string system, string text, List<string> pictures, LabAiChoice ai, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(Limit);
        var (answer, error) = await ApiClient.AskAsync(ai.Model, ai.Effort, system, text, limit.Token, pictures);
        if (ct.IsCancellationRequested) return (null, null);
        if (answer is null && error is null) return (null, TimedOut);
        return (answer, error);
    }

    private static async Task<(string? text, string? error)> Claude(string system, string text, List<string> pictures, LabAiChoice ai, string? accountHome, CancellationToken ct)
    {
        string? cli = ClaudeSession.FindCli(Settings.Current.ClaudePath);
        if (cli is null) return (null, AiErrors.ClaudeMissing);
        string? systemFile = null;
        try
        {
            var args = OneShot.ClaudeArgs(ClaudeCatalog.CliModel(ai.Model, accountHome), ai.Effort, system, false, streamJson: true);
            if (system.Length > InlineSystemMax)
            {
                systemFile = Path.Combine(OneShot.WorkDir(), "lab-" + Guid.NewGuid().ToString("N") + ".md");
                await File.WriteAllTextAsync(systemFile, system, ct);
                UseSystemFile(args, systemFile);
            }
            var psi = OneShot.Psi(cli);
            AiAccounts.UseHome(psi, "claude", accountHome);
            foreach (string a in args) psi.ArgumentList.Add(a);
            var (code, output, error) = await OneShot.RunCli(psi, await Task.Run(() => LabStreamJson.UserLine(text, pictures), ct) + "\n", ct, Limit, TimedOut);
            if (ct.IsCancellationRequested) return (null, null);
            if (error == TimedOut) return (null, TimedOut);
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

    /// `--system-prompt <text>` becomes `--system-prompt-file <path>`.
    public static void UseSystemFile(List<string> args, string file)
    {
        int at = args.IndexOf("--system-prompt");
        if (at < 0 || at + 1 >= args.Count) return;
        args[at] = "--system-prompt-file";
        args[at + 1] = file;
    }

    private static async Task<(string? text, string? error)> Codex(string system, string text, List<string> pictures, LabAiChoice ai, string? accountHome, CancellationToken ct)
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
            var (code, output, error) = await OneShot.RunCli(psi, text, ct, Limit, TimedOut);
            if (ct.IsCancellationRequested) return (null, null);
            if (error == TimedOut) return (null, TimedOut);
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

    private static async Task<(string? text, string? error)> Omp(string system, string text, List<string> pictures, LabAiChoice ai, CancellationToken ct)
    {
        string? exe = OmpCli.FindCli();
        if (exe is null) return (null, AiErrors.OmpMissing);
        var psi = OmpCli.Psi(exe);
        var args = OmpCli.OneShotArgs(AiModels.OmpSlug(ai.Model) ?? ai.Model, ai.Effort, system);
        args.AddRange(pictures.Select(p => "@" + p)); // omp attaches a file named with a leading @
        if (args.Sum(a => a.Length + 1) > OmpArgumentsMax) return (null, Tr("지침이 너무 길어 omp로 보낼 수 없습니다. 다른 AI를 고르세요.", "The instructions are too long for omp. Pick another AI."));
        foreach (string a in args) psi.ArgumentList.Add(a);
        var (code, output, error) = await OneShot.RunCli(psi, text, ct, Limit, TimedOut);
        if (ct.IsCancellationRequested) return (null, null);
        if (error == TimedOut) return (null, TimedOut);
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
