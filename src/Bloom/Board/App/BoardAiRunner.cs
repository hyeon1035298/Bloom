using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Ai;
using Bloom.Core;

namespace Bloom.Board.App;

/// Runs one board AI turn: the agent, given only the board MCP (and web search), until it is done. Tests put in their
/// own; Bloom's is ClaudeBoardRunner.
internal interface IBoardAiRunner
{
    /// Reports what the agent writes and the tools it calls as they come (on any thread). Throws
    /// OperationCanceledException when `ct` ([중지]) ends it.
    Task<BoardAiRunResult> RunAsync(BoardAiLaunch launch, Action<BoardAiEvent> onEvent, CancellationToken ct);
}

/// One turn as the runner starts it. McpConfigJson is the whole --mcp-config: the board MCP and no other server.
internal sealed record BoardAiLaunch(
    string BoardId,
    string RunId,
    string BatchId,
    string Prompt,
    string SystemPrompt,
    string McpConfigJson,
    IReadOnlyList<string> AllowedTools);

internal abstract record BoardAiEvent;

/// One assistant message.
internal sealed record BoardAiText(string Text) : BoardAiEvent;

/// The agent called a tool (its MCP prefix taken off: "board_add_items", "WebSearch").
internal sealed record BoardAiToolCall(string Tool) : BoardAiEvent;

internal sealed record BoardAiRunResult(bool Ok, string? Error = null);

/// `claude -p` for the board chat, following ClaudeLaunch's conventions (stream-json out, no setting source of the
/// user's, --strict-mcp-config, the config file outside the CLI's folder, a clean environment), but with WebSearch as
/// its only built-in tool and the board MCP as its only server: no Read, Write, Bash and no `pc` (ADR 0003).
internal sealed class ClaudeBoardRunner : IBoardAiRunner
{
    public const string DefaultModel = "sonnet";

    /// Without it the API holds a tool's argument back until each value is whole: a card's program then comes in one
    /// burst at its end, and its draft never shows while it is being written.
    private const string FineGrainedToolStreaming = "CLAUDE_CODE_ENABLE_FINE_GRAINED_TOOL_STREAMING";

    /// Bloom's job for the board AI's CLI processes (KILL_ON_JOB_CLOSE): whatever the CLI starts goes with Bloom.
    private static readonly Lazy<CommandJob?> Job = new(CommandJob.Create);

    private readonly string? cliPath;
    private readonly string model;

    public ClaudeBoardRunner(string? cliPath = null, string model = DefaultModel)
    {
        this.cliPath = cliPath;
        this.model = model;
    }

    /// The arguments; the prompt goes in on stdin. `userSettings`: the account's settings.json text (its sign-in keys only
    /// are carried over, hooks are off: ClaudeLaunch.Settings). Partial messages are on so the reply and the tools'
    /// arguments come piece by piece while they are written (ParseLine).
    public static List<string> BuildArgs(BoardAiLaunch launch, string mcpConfigPath, string model, string? userSettings = null) =>
    [
        "-p", "--output-format", "stream-json", "--verbose", "--include-partial-messages",
        "--model", model, "--system-prompt", launch.SystemPrompt,
        "--tools", "WebSearch", "--allowedTools", string.Join(",", launch.AllowedTools),
        "--strict-mcp-config", "--mcp-config", mcpConfigPath,
        "--disable-slash-commands", "--setting-sources", "", "--permission-mode", "default",
        "--settings", ClaudeLaunch.Settings(thinkingOff: false, userSettings),
    ];

    public async Task<BoardAiRunResult> RunAsync(BoardAiLaunch launch, Action<BoardAiEvent> onEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(launch);
        ArgumentNullException.ThrowIfNull(onEvent);
        if (ClaudeSession.FindCli(cliPath) is not { } exe) return new BoardAiRunResult(false, AiErrors.ClaudeMissing);
        string cwd = Path.Combine(Paths.Local, "ai", "board");
        Directory.CreateDirectory(cwd);
        Directory.CreateDirectory(ClaudeLaunch.McpDir);
        string config = Path.Combine(ClaudeLaunch.McpDir, $"mcp-board-{launch.RunId}.json");
        await File.WriteAllTextAsync(config, launch.McpConfigJson, ct).ConfigureAwait(false);
        Process? process = null;
        try
        {
            var psi = Cli.RedirectedPsi(exe, cwd);
            foreach (string a in BuildArgs(launch, config, model, ClaudeLaunch.UserSettings(null))) psi.ArgumentList.Add(a);
            Cli.CleanEnvironment(psi);
            psi.Environment[FineGrainedToolStreaming] = "1";
            var cli = ChildProcess.Spawn(psi) ?? throw new InvalidOperationException("claude did not start");
            process = cli;
            // joined at once (Process.Start can't create it suspended): its MCP relay and anything else it starts join too
            if (Job.Value is { } job && !job.Add(cli.Handle)) Log.Write($"board ai: pid {cli.Id} not in Bloom's job");
            using var kill = ct.Register(() => Kill(cli));
            _ = cli.StandardError.ReadToEndAsync(CancellationToken.None); // drained so it never blocks the CLI
            await cli.StandardInput.WriteAsync(launch.Prompt.AsMemory(), ct).ConfigureAwait(false);
            cli.StandardInput.Close();
            BoardAiRunResult? result = null;
            var toolBlocks = new Dictionary<int, string>();
            while (await cli.StandardOutput.ReadLineAsync(ct).ConfigureAwait(false) is { } line)
                result = ParseLine(line, onEvent, toolBlocks) ?? result;
            await cli.WaitForExitAsync(ct).ConfigureAwait(false);
            return result ?? new BoardAiRunResult(cli.ExitCode == 0, cli.ExitCode == 0 ? null : AiErrors.ClaudeNoAnswer);
        }
        finally
        {
            if (process is not null)
            {
                Kill(process); // an exception or a cancel on the way out never leaves the CLI running
                process.Dispose();
            }
            try
            {
                File.Delete(config);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // ClaudeSession clears old config files on its next start
            }
        }
    }

    /// One stream-json line: assistant text and tool calls go to `onEvent`; the final "result" line is the outcome. A
    /// partial-message line becomes BoardAiTextDelta, BoardAiToolStart, BoardAiToolInputDelta or BoardAiToolEnd as it
    /// comes, ahead of the whole message; `toolBlocks` holds the turn's tool_use blocks still being written by their
    /// index (a piece names its block by index only), and without it tool pieces are skipped.
    internal static BoardAiRunResult? ParseLine(string line, Action<BoardAiEvent> onEvent, Dictionary<int, string>? toolBlocks = null)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        if (line.Contains(ClaudeStreamJson.Marker, StringComparison.Ordinal))
        {
            if (ClaudeStreamJson.Read(line) is { } piece) OnPiece(piece, onEvent, toolBlocks);
            return null;
        }
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("type", out var type)) return null;
            if (type.GetString() == "result")
            {
                bool error = root.TryGetProperty("is_error", out var e) && e.ValueKind == JsonValueKind.True;
                return new BoardAiRunResult(!error, error ? AiErrors.ClaudeNoAnswer : null);
            }
            if (type.GetString() != "assistant" || !root.TryGetProperty("message", out var message)
                || !message.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array) return null;
            foreach (var part in content.EnumerateArray())
            {
                string? kind = part.TryGetProperty("type", out var k) ? k.GetString() : null;
                if (kind == "text" && part.TryGetProperty("text", out var text) && text.GetString() is { Length: > 0 } t) onEvent(new BoardAiText(t));
                else if (kind == "tool_use" && part.TryGetProperty("name", out var name) && name.GetString() is { Length: > 0 } n) onEvent(new BoardAiToolCall(BoardAiCoordinator.ToolName(n)));
            }
        }
        catch (JsonException)
        {
            // not a stream-json line (a warning the CLI printed)
        }
        return null;
    }

    private static void OnPiece(ClaudeStreamPiece piece, Action<BoardAiEvent> onEvent, Dictionary<int, string>? toolBlocks)
    {
        switch (piece.Kind)
        {
            case ClaudeStreamPieceKind.TextDelta when piece.Text is { Length: > 0 } text:
                onEvent(new BoardAiTextDelta(text));
                break;
            case ClaudeStreamPieceKind.ToolStart when toolBlocks is not null && piece.Id is { } id && piece.Tool is { } tool:
                toolBlocks[piece.Index] = id;
                onEvent(new BoardAiToolStart(id, BoardAiCoordinator.ToolName(tool)));
                break;
            case ClaudeStreamPieceKind.ToolInputDelta when toolBlocks is not null && piece.Text is { Length: > 0 } json && toolBlocks.TryGetValue(piece.Index, out string? call):
                onEvent(new BoardAiToolInputDelta(call, json));
                break;
            case ClaudeStreamPieceKind.BlockEnd when toolBlocks is not null && toolBlocks.Remove(piece.Index, out string? ended):
                onEvent(new BoardAiToolEnd(ended));
                break;
        }
    }

    private static void Kill(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // it ended on its own
        }
    }
}
