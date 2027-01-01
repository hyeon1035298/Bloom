using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.Ai;

/// ChatGPT's plan usage from Codex's own app-server (`codex app-server`, JSON-RPC over stdin/stdout): initialize, then
/// `account/rateLimits/read` and `account/read` (the e-mail). No model call; the login stays Codex's, and Codex keeps
/// its tokens fresh itself. The server is closed as soon as it answers.
internal static class CodexUsage
{
    /// One look at one account (an added one's folder goes in as CODEX_HOME).
    public static async Task<UsageLookup> Ask(string exe, AiAccount account)
    {
        var psi = OneShot.Psi(exe);
        psi.ArgumentList.Add("app-server");
        AiAccounts.UseHome(psi, "chatgpt", account.Home);
        psi.RedirectStandardError = false; // its log is not read: left unredirected, it can never fill a pipe and block
        psi.StandardErrorEncoding = null;
        Process? p = null;
        try
        {
            p = ChildProcess.Spawn(psi);
            if (p is null) return default;
            string version = typeof(CodexUsage).Assembly.GetName().Version?.ToString(3) ?? "0";
            await p.StandardInput.WriteLineAsync("{\"method\":\"initialize\",\"id\":0,\"params\":{\"clientInfo\":{\"name\":\"bloom\",\"title\":\"Bloom\",\"version\":\"" + version + "\"}}}");
            await p.StandardInput.WriteLineAsync("{\"method\":\"initialized\"}");
            await p.StandardInput.WriteLineAsync("{\"method\":\"account/rateLimits/read\",\"id\":1}");
            await p.StandardInput.WriteLineAsync("{\"method\":\"account/read\",\"id\":2,\"params\":{}}");
            await p.StandardInput.FlushAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            return await Replies(p.StandardOutput, timeout.Token);
        }
        catch (Exception e)
        {
            if (e is not OperationCanceledException) Log.Error("ai usage codex", e);
            return default;
        }
        finally
        {
            try
            {
                p?.Kill(true);
            }
            catch
            {
                /* gone */
            }
            p?.Dispose();
        }
    }

    /// The two replies can arrive in either order. A missing account/read (older CLIs) does not cost us
    /// the numbers. An explicit null account, unlike a timeout, does mean the account signed out.
    internal static async Task<UsageLookup> Replies(TextReader reader, CancellationToken ct)
    {
        UsageAccount? usage = null;
        string? email = null;
        bool limitsDone = false, accountDone = false;
        try
        {
            while (!(limitsDone && accountDone) && await reader.ReadLineAsync(ct) is { } line)
            {
                if (!line.StartsWith('{')) continue;
                try
                {
                    using var doc = JsonDocument.Parse(line);
                    var root = doc.RootElement;
                    if (root.TryGetProperty("method", out _)) continue;
                    long id = ApiJson.Num(root, "id");
                    if (id is not (1 or 2)) continue;
                    if (root.TryGetProperty("error", out var error) && UsageLookup.Failed(ApiJson.Str(error, "message")).SignedOut)
                        return UsageLookup.NeedsLogin;
                    root.TryGetProperty("result", out var result);
                    if (id == 1)
                    {
                        limitsDone = true;
                        if (result.ValueKind == JsonValueKind.Object && result.TryGetProperty("rateLimits", out var rl)) usage = Read(rl);
                    }
                    else
                    {
                        accountDone = true;
                        if (result.ValueKind != JsonValueKind.Object || !result.TryGetProperty("account", out var account)) continue;
                        if (account.ValueKind == JsonValueKind.Null) return UsageLookup.NeedsLogin;
                        if (ApiJson.Str(account, "email") is { Length: > 0 } who) email = who;
                    }
                }
                catch (JsonException) { /* a bad line is not the end of the replies */ }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { /* keep a reading already received */ }
        return usage is null ? default : new UsageLookup(usage with { Who = email });
    }

    /// { primary, secondary: { usedPercent, windowDurationMins, resetsAt (unix s) }, planType }.
    internal static UsageAccount? Read(JsonElement rl)
    {
        if (rl.ValueKind != JsonValueKind.Object) return null;
        var now = DateTime.Now;
        var limits = new List<UsageLimit>(2);
        foreach (string key in new[] { "primary", "secondary" })
        {
            if (!rl.TryGetProperty(key, out var w) || w.ValueKind != JsonValueKind.Object) continue;
            if (UsageLimit.ChatGpt(Num(w, "usedPercent"), Num(w, "windowDurationMins"), Num(w, "resetsAt"), now) is { } limit)
                limits.Add(limit);
        }
        if (limits.Count == 0) return null;
        return new UsageAccount("ChatGPT", UsageAccount.ChatGptPlan(ApiJson.Str(rl, "planType")), limits, now);
    }

    private static double? Num(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
}
