using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.Ai;

/// One question, one answer, no conversation kept: a fresh CLI call with its own system prompt and no tools
/// (translation, AI 빠른 동작, icon drawing). Claude Code (`claude -p`), Codex (`codex exec`) or omp (`omp -p`), each with the
/// user's own login, or an API model with the user's key (ApiClient). Every call counts against the user's plan.
internal static class OneShot
{
    /// A web search can take a while: a call with it waits this long, one without it 90 s.
    private static readonly TimeSpan WebTimeout = TimeSpan.FromSeconds(180), PlainTimeout = TimeSpan.FromSeconds(90);

    /// → (answer, null) or (null, error); (null, null) when cancelled. `name` picks the demo answer. `web`: the
    /// model may search and read the web (read-only, nothing asks; 내 AI 명령) — the API models have no tools either way.
    public static async Task<(string? text, string? error)> Ask(string system, string text, string provider, string model, string? effort, string name, CancellationToken ct, bool web = false)
    {
        text = text.Trim();
        if (text.Length == 0) return ("", null);
        if (Demo.On) return await DemoAnswers.Ask(name, text, ct); // recording mode: nothing is asked
        if (text.Length > 12000) text = text[..12000];
        if (provider == "api") return await ApiClient.AskAsync(model, effort, system, text, ct);
        if (provider == "omp") return await Omp(system, text, model, effort, web, ct);
        string? accountHome = AiAccounts.ChatHome(provider);
        return provider == "chatgpt" ? await Codex(system, text, model, effort, accountHome, web, ct) : await Claude(system, text, model, effort, accountHome, web, ct);
    }

    private static async Task<(string? text, string? error)> Claude(string system, string text, string model, string? effort, string? accountHome, bool web, CancellationToken ct)
    {
        string? cli = ClaudeSession.FindCli(Settings.Current.ClaudePath);
        if (cli is null) return (null, AiErrors.ClaudeMissing);
        var psi = Psi(cli);
        AiAccounts.UseHome(psi, "claude", accountHome);
        foreach (string a in ClaudeArgs(ClaudeCatalog.CliModel(model, accountHome), effort, system, web)) psi.ArgumentList.Add(a);
        var (code, output, error) = await RunCli(psi, text, ct, web ? WebTimeout : PlainTimeout);
        if (ct.IsCancellationRequested) return (null, null);
        if (code != 0 || output.Trim().Length == 0) return (null, Tail(error, output, Tr("Claude의 응답이 없습니다. 다시 시도하세요.", "No response from Claude. Please try again.")));
        return (output.Trim(), null);
    }

    /// `claude -p`'s arguments: Bloom's system prompt, no tools (or web search and fetch), no MCP servers, slash commands or
    /// hooks, thinking per `effort` (null / "fast" = off). `cliModel` is what `--model` gets (ClaudeCatalog.CliModel; null:
    /// none, the account's own default). `streamJson`: the question comes as one stream-json line (so it can carry pictures)
    /// and the answer as stream-json events instead of plain text.
    public static List<string> ClaudeArgs(string? cliModel, string? effort, string system, bool web, bool streamJson = false)
    {
        bool fast = effort is null or "fast";
        var args = new List<string> { "-p", "--no-session-persistence" };
        if (cliModel is not null) args.AddRange(new[] { "--model", cliModel });
        args.AddRange(new[] { "--output-format", streamJson ? "stream-json" : "text" });
        if (streamJson) args.AddRange(new[] { "--input-format", "stream-json", "--verbose" });
        args.AddRange(new[]
        {
            "--system-prompt", system,
            "--tools", web ? "WebSearch,WebFetch" : "", "--strict-mcp-config", "--disable-slash-commands", "--name", "Bloom",
            "--settings", fast ? "{\"disableAllHooks\":true,\"alwaysThinkingEnabled\":false}" : "{\"disableAllHooks\":true}",
        });
        if (web)
        {
            args.Add("--allowedTools");
            args.Add("WebSearch,WebFetch");
        }
        if (!fast)
        {
            args.Add("--effort");
            args.Add(effort!);
        }
        return args;
    }

    /// `omp -p`: no tools, nothing saved, an empty folder, Bloom's system prompt instead of omp's (OmpCli.OneShotArgs); the
    /// question goes in on stdin. `model` is Bloom's id ("omp:provider/model"); `effort` null = thinking off.
    private static async Task<(string? text, string? error)> Omp(string system, string text, string model, string? effort, bool web, CancellationToken ct)
    {
        string? exe = OmpCli.FindCli();
        if (exe is null) return (null, AiErrors.OmpMissing);
        var psi = OmpCli.Psi(exe);
        foreach (string a in OmpCli.OneShotArgs(AiModels.OmpSlug(model) ?? model, effort, system, web)) psi.ArgumentList.Add(a);
        var (code, output, error) = await RunCli(psi, text, ct, web ? WebTimeout : PlainTimeout);
        if (ct.IsCancellationRequested) return (null, null);
        if (code != 0 || output.Trim().Length == 0) return (null, OmpTail(error, output));
        return (output.Trim(), null);
    }

    /// omp's stderr has a "Working..." progress line before the real message.
    public static string OmpProgressless(string error) => string.Join('\n', error.Split('\n').Where(l => l.Trim().Length > 0 && !l.Trim().StartsWith("Working", StringComparison.Ordinal)));

    public static string OmpTail(string error, string output)
    {
        string e = OmpProgressless(error);
        return e.Length > 0 ? AiErrors.Omp(e) : output.Trim().Length > 0 ? AiErrors.Omp(output.Trim()) : AiErrors.OmpNoAnswer;
    }

    private static async Task<(string? text, string? error)> Codex(string system, string text, string model, string? effort, string? accountHome, bool web, CancellationToken ct)
    {
        string? exe = CodexSession.FindCli(Settings.Current.CodexPath);
        if (exe is null) return (null, AiErrors.CodexMissing);
        string cwd = WorkDir();
        // A custom action's instructions can contain private text. Only this run may read them, even
        // when another action starts before it finishes.
        string instructions = Path.Combine(cwd, "once-" + Guid.NewGuid().ToString("N") + ".md");
        (int code, string output, string error) result;
        try
        {
            await File.WriteAllTextAsync(instructions, system, ct);
            var psi = Psi(exe);
            AiAccounts.UseHome(psi, "chatgpt", accountHome);
            _ = CodexAuth.Unsaved(accountHome); // tokens the light way refreshed go in first
            foreach (string a in CodexArgs(cwd, instructions, model, effort, web)) psi.ArgumentList.Add(a);
            result = await RunCli(psi, text, ct, web ? WebTimeout : PlainTimeout);
        }
        finally
        {
            CodexSession.TryDeleteInstructions(instructions);
        }
        var (code, output, error) = result;
        if (ct.IsCancellationRequested) return (null, null);
        var (answer, failure) = CodexResult(output);
        if (answer is { Length: > 0 }) return (answer.Trim(), null);
        if (failure is not null) return (null, AiErrors.Friendly(failure, true));
        return (null, Tail(error, "", code == 0 ? Tr("ChatGPT의 응답이 없습니다. 다시 시도하세요.", "No response from ChatGPT. Please try again.") : Tr("Codex가 응답하지 못했습니다. 다시 시도하세요", "Codex failed to respond. Try again"), true));
    }

    /// `codex exec`'s arguments for one answer: read-only, no shell tool, no user config (so no MCP servers start), the
    /// instructions file as the model's own, the prompt on stdin ("-"), `images` attached.
    public static List<string> CodexArgs(string cwd, string instructions, string model, string? effort, bool web, IEnumerable<string>? images = null)
    {
        var args = new List<string> { "exec", "--ephemeral", "--json", "--skip-git-repo-check", "--ignore-user-config", "--sandbox", "read-only", "--cd", cwd, "--color", "never" };
        args.AddRange(Cli.CodexNoShell);
        if (AiModels.GptSlug(model) is { } slug)
        {
            args.Add("--model");
            args.Add(slug);
        }
        foreach (string c in new[]
        {
            $"model_reasoning_effort=\"{effort ?? AiModels.Fit(model, "minimal")}\"",
            $"model_instructions_file='{instructions}'",
            "include_environment_context=false",
            "include_permissions_instructions=false",
        })
        {
            args.Add("-c");
            args.Add(c);
        }
        if (web)
        {
            args.Add("-c");
            args.Add("web_search=\"live\"");
        }
        if (images is not null)
            foreach (string image in images) args.Add("--image=" + image); // one value each: "-" stays the prompt
        args.Add("-");
        return args;
    }

    /// The last agent message and the failure (if any) in `codex exec --json` output.
    public static (string? answer, string? failure) CodexResult(string output)
    {
        string? answer = null, failure = null;
        foreach (string line in output.Split('\n'))
        {
            if (!line.TrimStart().StartsWith('{')) continue;
            try
            {
                using var doc = JsonDocument.Parse(line);
                var r = doc.RootElement;
                string type = r.TryGetProperty("type", out var t) ? t.GetString() ?? "" : "";
                if (type == "item.completed" && r.TryGetProperty("item", out var it) && it.TryGetProperty("type", out var itype) && itype.GetString() == "agent_message"
                    && it.TryGetProperty("text", out var tx))
                    answer = tx.GetString();
                else if (type is "turn.failed" or "error")
                    failure = r.ToString();
            }
            catch (JsonException)
            {
                /* a log line */
            }
        }
        return (answer, failure);
    }

    /// The CLIs' working folder (Local\ai): no project files around, nothing to read by accident.
    public static string WorkDir()
    {
        string keep = Paths.InLocal(@"ai\.keep");
        if (!File.Exists(keep))
        {
            try
            {
                using (new FileStream(keep, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite)) { } // the usage looks start two CLIs at once
            }
            catch (IOException)
            {
                /* the other one made it */
            }
        }
        return Path.GetDirectoryName(keep)!;
    }

    public static ProcessStartInfo Psi(string exe)
    {
        var psi = Cli.RedirectedPsi(exe, WorkDir());
        Cli.CleanEnvironment(psi);
        return psi;
    }

    /// Runs the CLI with `input` on stdin; `limit` (90 s when not given, Timeout.InfiniteTimeSpan for none) at most, then
    /// `timedOut` (the 90 s text when not given) is the error. `line`: each line of its output as it comes (on a worker
    /// thread, without its line break); the output returned is the same either way.
    public static async Task<(int code, string output, string error)> RunCli(ProcessStartInfo psi, string input, CancellationToken ct, TimeSpan? limit = null, string? timedOut = null, Action<string>? line = null)
    {
        Process? p = null;
        try
        {
            p = ChildProcess.Spawn(psi);
            if (p is null) return (-1, "", AiErrors.StartFailed);
            // the limit and a cancel cover the input too: a CLI that stops before reading it all would hold the write up
            // for good. The token stops a write that heeds it; ending the CLI then stops one that doesn't.
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(limit ?? PlainTimeout);
            var outTask = line is null ? p.StandardOutput.ReadToEndAsync(timeout.Token) : ReadLines(p.StandardOutput, line, timeout.Token);
            var errTask = p.StandardError.ReadToEndAsync(timeout.Token);
            try
            {
                using (timeout.Token.Register(static cli => Kill((Process)cli!), p))
                {
                    await p.StandardInput.WriteAsync(input.AsMemory(), timeout.Token);
                    p.StandardInput.Close(); // flushing the last buffered characters can block too
                }
                await p.WaitForExitAsync(timeout.Token);
                // A launcher can exit before a helper closes its copies of stdout and stderr.
                var output = await Task.WhenAll(outTask, errTask).WaitAsync(timeout.Token);
                return (p.ExitCode, output[0], output[1]);
            }
            catch (Exception e) when (e is OperationCanceledException || (e is IOException && timeout.IsCancellationRequested))
            {
                Kill(p);
                return (-1, "", ct.IsCancellationRequested ? "" : timedOut ?? AiErrors.TimedOut);
            }
        }
        catch (Exception e)
        {
            if (p is not null) Kill(p);
            Log.Error("one-shot", e);
            return (-1, "", e.Message);
        }
        finally
        {
            p?.Dispose();
        }
    }

    /// Ends the CLI and what it started.
    private static void Kill(Process p)
    {
        try
        {
            p.Kill(true);
        }
        catch
        {
            /* gone */
        }
    }

    /// The whole of `reader` as ReadToEndAsync gives it, each line handed to `line` once its break has come (the last one
    /// at the end).
    private static async Task<string> ReadLines(StreamReader reader, Action<string> line, CancellationToken ct)
    {
        var all = new StringBuilder();
        var pending = new StringBuilder();
        var buffer = new char[4096];
        int n;
        while ((n = await reader.ReadAsync(buffer.AsMemory(), ct)) > 0)
        {
            all.Append(buffer, 0, n);
            for (int i = 0; i < n; i++)
            {
                if (buffer[i] != '\n')
                {
                    pending.Append(buffer[i]);
                    continue;
                }
                ct.ThrowIfCancellationRequested();
                line(pending.ToString().TrimEnd('\r'));
                pending.Clear();
            }
        }
        if (pending.Length > 0 && !ct.IsCancellationRequested) line(pending.ToString().TrimEnd('\r'));
        return all.ToString();
    }

    public static string Short(string s) => AiErrors.Head(s, 160);

    /// A failed call's words: what its stderr (or `output`) said as AiErrors.Friendly has it, else `fallback`.
    public static string Tail(string error, string output, string fallback, bool chatgpt = false)
    {
        string e = (error.Trim().Length > 0 ? error : output).Trim();
        if (e.Length == 0) return fallback;
        return AiErrors.Friendly(e, chatgpt);
    }
}
