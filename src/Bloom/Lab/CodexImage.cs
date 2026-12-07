using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Ai;
using Bloom.Core;

namespace Bloom.Lab;

/// A picture drawn by ChatGPT through the user's Codex CLI and its built-in image tool.
///
/// Codex 0.174 has the tool on by default (`codex features list`: image_generation, stable) and a bundled "imagegen" skill
/// that sends the model to it; nothing has to be enabled. The tool keeps what it draws under the Codex home
/// (`generated_images`), which Bloom never reads, so the run is told to copy the finished PNG into its own working folder
/// and that folder is the only place its sandbox may write (workspace-write, no extra folders). Bloom then finds the file
/// there. The run keeps Codex's own instructions and shell tool (the copy is a shell command), so unlike LabAi's answers it
/// is not a no-tools call; one at a time. Like LabAi's calls it has no time limit (중지 ends it), and with a step 실험 채팅
/// shows what it is doing.
internal static class CodexImage
{
    private static readonly SemaphoreSlim OneAtATime = new(1, 1);

    /// A ChatGPT account is set up in Bloom and Codex is on this PC (an added account must have signed in; the default
    /// one is taken as signed in, and a run says otherwise).
    public static bool Available => !Demo.On && CodexSession.FindCli(Settings.Current.CodexPath) is not null && AiAccounts.SignedIn(AiAccounts.Chat("chatgpt"));

    /// → (the new PNG in `outDir`, null) or (null, error); (null, null) when cancelled. `reference`: a picture the new one
    /// should follow, or null. `step`: the 실험 채팅 step the run shows in (it ends with the run).
    public static async Task<(string? png, string? error)> Generate(string prompt, string? reference, string outDir, CancellationToken ct, LabStep? step = null)
    {
        string? png = null, error = null;
        try
        {
            (png, error) = await Draw(prompt, reference, outDir, step, ct);
            return (png, error);
        }
        finally
        {
            // the picture shows on the screen; the step only says it was made
            if (step is not null && png is not null) step.End(LabStatus.Done);
            else if (step is not null) LabAi.End(step, null, error, ct);
        }
    }

    private static async Task<(string? png, string? error)> Draw(string prompt, string? reference, string outDir, LabStep? step, CancellationToken ct)
    {
        if (Demo.On) return (null, Tr("녹화 모드에서는 이미지를 만들 수 없습니다", "Cannot draw pictures in recording mode"));
        string? exe = CodexSession.FindCli(Settings.Current.CodexPath);
        if (exe is null) return (null, AiErrors.CodexMissing);
        try
        {
            await OneAtATime.WaitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            return (null, null);
        }
        try
        {
            Directory.CreateDirectory(outDir);
            string name = "image-" + Guid.NewGuid().ToString("N")[..8] + ".png";
            var before = Pngs(outDir);
            var psi = Cli.RedirectedPsi(exe, outDir);
            Cli.CleanEnvironment(psi);
            AiAccounts.UseHome(psi, "chatgpt", AiAccounts.ChatHome("chatgpt"));
            _ = CodexAuth.Unsaved(AiAccounts.ChatHome("chatgpt")); // tokens the light way refreshed go in first
            foreach (string a in Args(outDir, reference)) psi.ArgumentList.Add(a);
            var (code, output, error) = await OneShot.RunCli(psi, Instructions(prompt, name, reference is not null), ct, Timeout.InfiniteTimeSpan, line: step is null ? null : line => LabAi.CodexFeed(line, step));
            if (ct.IsCancellationRequested) return (null, null);
            if (Find(outDir, name, before) is { } png) return (png, null);
            var (answer, failure) = OneShot.CodexResult(output);
            if (failure is not null) return (null, AiErrors.Friendly(failure, true));
            if (code != 0) return (null, OneShot.Tail(error, "", Tr("Codex 응답 실패 · 다시 시도하세요", "Codex response failed · Please try again"), true));
            return (null, Tr("ChatGPT가 이미지를 만들지 못했습니다. 다시 시도하세요.", "ChatGPT did not make a picture. Please try again.") + (answer is { Length: > 0 } ? "\n\n" + AiErrors.Head(answer.Trim(), AiErrors.ShownChars) : ""));
        }
        finally
        {
            OneAtATime.Release();
        }
    }

    /// `codex exec` in `outDir`: it may write there only, on the account's own login and no user config (no MCP servers start).
    public static List<string> Args(string outDir, string? reference)
    {
        var args = new List<string> { "exec", "--json", "--skip-git-repo-check", "--ignore-user-config", "--sandbox", "workspace-write", "--cd", outDir, "--color", "never" };
        if (reference is not null && File.Exists(reference)) args.Add("--image=" + reference); // one value: "-" stays the prompt
        args.Add("-");
        return args;
    }

    /// What the run is asked, on stdin.
    public static string Instructions(string prompt, string fileName, bool hasReference) =>
        "Make one picture with your built-in image generation tool (image_gen). Do not use any other way to draw it. "
        + (hasReference ? "The attached picture is a reference for the picture to make. " : "")
        + "The tool saves its result under generated_images in the Codex home folder (CODEX_HOME, else .codex in the user profile). "
        + "When the picture exists, copy that PNG file into the current folder as " + fileName + " and do not write anywhere else. "
        + "Then reply with that file name only.\n\nThe picture:\n" + prompt;

    /// The PNGs in a folder (full paths).
    private static HashSet<string> Pngs(string dir) => Directory.EnumerateFiles(dir, "*.png").ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// The file the run was asked to write, else a PNG that was not there before (the newest).
    public static string? Find(string dir, string name, ISet<string> before)
    {
        string wanted = Path.Combine(dir, name);
        if (File.Exists(wanted) && new FileInfo(wanted).Length > 0) return wanted;
        return Directory.EnumerateFiles(dir, "*.png")
            .Where(p => !before.Contains(p) && new FileInfo(p).Length > 0)
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
    }
}
