using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Core;
using static Bloom.Ai.ApiJson;

namespace Bloom.Ai;

/// Asks a Claude account's own Claude Code which models it offers: `claude -p` on stream-json is sent one initialize
/// control request and answers with the account's model list, no model turn spent; its stdin closes and it ends right
/// after. It starts as a chat's does (ClaudeLaunch: none of the user's settings but the sign-in keys, hooks off, Bloom's
/// cleaned environment, the account's folder), so it lists what a chat on that account can run. Only `models` is read
/// from the answer; the rest of it (the account's details among it) is passed over.
internal static class ClaudeModelQuery
{
    private const string RequestId = "bloom-models";

    /// The one line written to the CLI.
    public const string Request = "{\"type\":\"control_request\",\"request_id\":\"" + RequestId + "\",\"request\":{\"subtype\":\"initialize\"}}";

    /// The longest the CLI may take to answer before it is ended.
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    /// The longest it may take to end once its stdin is closed.
    private const int EndMs = 2000;

    /// The CLI's arguments; `settings` is the --settings JSON (ClaudeLaunch.Settings).
    public static List<string> Args(string settings) => new()
    {
        "-p", "--input-format", "stream-json", "--output-format", "stream-json", "--verbose",
        "--strict-mcp-config", "--disable-slash-commands", "--setting-sources", "", "--settings", settings,
    };

    /// A line of the CLI's output → the models when it is the answer to Request (none when the CLI refused it); null for
    /// any other line. A model the CLI marks disabled is left out.
    public static ClaudeModel[]? Parse(string line)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || Str(root, "type") != "control_response"
                || !root.TryGetProperty("response", out var response) || Str(response, "request_id") != RequestId)
                return null;
            var list = new List<ClaudeModel>();
            if (Str(response, "subtype") != "success" || !response.TryGetProperty("response", out var answer)
                || answer.ValueKind != JsonValueKind.Object || !answer.TryGetProperty("models", out var models) || models.ValueKind != JsonValueKind.Array)
                return list.ToArray();
            foreach (var m in models.EnumerateArray())
            {
                string value = Str(m, "value");
                if (value.Length == 0 || True(m, "disabled")) continue;
                var levels = new List<string>();
                if (True(m, "supportsEffort") && m.TryGetProperty("supportedEffortLevels", out var supported) && supported.ValueKind == JsonValueKind.Array)
                    foreach (var level in supported.EnumerateArray())
                        if (level.ValueKind == JsonValueKind.String && level.GetString() is { Length: > 0 } l) levels.Add(l);
                list.Add(new ClaudeModel(value, Str(m, "resolvedModel"), Str(m, "displayName"), Str(m, "description"),
                    levels.ToArray(), True(m, "supportsThinkingOff"), True(m, "supportsFastMode")));
            }
            return list.ToArray();
        }
        catch (JsonException)
        {
            return null; // a log line
        }
    }

    /// Runs `exe` in `cwd` for the account in `home` (null: Claude Code's own folder) → its models, or null when it gave
    /// none (missing, signed out, too slow).
    public static async Task<ClaudeModel[]?> ReadAsync(string exe, string cwd, string? home, CancellationToken ct)
    {
        var psi = Cli.RedirectedPsi(exe, cwd);
        foreach (string a in Args(ClaudeLaunch.Settings(false, ClaudeLaunch.UserSettings(home)))) psi.ArgumentList.Add(a);
        Cli.CleanEnvironment(psi);
        AiAccounts.UseHome(psi, "claude", home);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(Limit);
        Process? p = null;
        try
        {
            p = ChildProcess.Spawn(psi);
            if (p is null) return null;
            _ = p.StandardError.ReadToEndAsync(timeout.Token); // drained, so a full pipe never holds it up
            await p.StandardInput.WriteAsync(Request + "\n");
            await p.StandardInput.FlushAsync(timeout.Token);
            while (await p.StandardOutput.ReadLineAsync(timeout.Token) is { } line)
                if (line.StartsWith('{') && Parse(line) is { } list) return list;
            return null;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            Log.Write("claude models: no answer in " + (int)Limit.TotalSeconds + " s");
            return null;
        }
        catch (Exception e) when (e is IOException or Win32Exception or InvalidOperationException)
        {
            Log.Error("claude models", e);
            return null;
        }
        finally
        {
            if (p is not null) End(p);
        }
    }

    /// Its stdin closes (the CLI ends on its own then); still there after EndMs, it is ended.
    private static void End(Process p)
    {
        try
        {
            p.StandardInput.Close();
            if (!p.WaitForExit(EndMs)) p.Kill(true);
        }
        catch (Exception e) when (e is IOException or Win32Exception or InvalidOperationException)
        {
            /* gone already */
        }
        finally
        {
            p.Dispose();
        }
    }
}
