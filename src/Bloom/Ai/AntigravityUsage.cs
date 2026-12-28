using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.Ai;

/// Gemini's plan usage through Antigravity CLI's own quota subcommand (`agy usage --json`): no model turn runs, nothing
/// counts against quota, and Bloom never reads credentials or OS keyrings directly.
internal static class AntigravityUsage
{
    /// The model rows of Antigravity's other group (Claude and GPT models share one quota): the card's page of them.
    public const string ThirdPartyModel = "Claude/GPT";

    private static readonly string[] EnvPrefixes =
    [
        "ANTIGRAVITY_", "AGY_", "GEMINI_", "T3_", "T3CODE_", "SSH_",
    ];

    /// Standalone `agy` CLI: configured path, Windows installer's `%LOCALAPPDATA%\agy\bin\agy.exe`,
    /// `%USERPROFILE%\.local\bin\agy.exe`, then PATH (`agy.exe` or `agy.cmd`). Never probes T3's bundled runtime.
    public static string? FindCli(string? custom)
    {
        if (!string.IsNullOrEmpty(custom) && File.Exists(custom)) return custom;
        foreach (string p in new[]
        {
            Path.Combine(Paths.LocalAppData, @"agy\bin\agy.exe"),
            Path.Combine(Paths.Home, @".local\bin\agy.exe"),
        })
        {
            if (File.Exists(p)) return p;
        }
        foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
        {
            string trimmed = dir.Trim();
            if (trimmed.Length == 0) continue;
            foreach (string exe in new[] { "agy.exe", "agy.cmd" })
            {
                try
                {
                    string p = Path.Combine(trimmed, exe);
                    if (File.Exists(p)) return p;
                }
                catch
                {
                    /* bad PATH entry */
                }
            }
        }
        return null;
    }

    /// Strips inherited agent-session and SSH variables (SSH_CONNECTION forces file-based token storage instead of
    /// Windows Credential Manager) and turns off background auto-update during one-off usage checks: otherwise each
    /// look that comes 15 minutes or more after agy's last check starts its detached updater, whose `agy --version`
    /// child opens a console window of its own, a black window flashing on the desktop every 10 to 20 minutes (#34).
    /// The value is "true": agy 1.5.25 ignores "1".
    internal static void CleanEnvironment(ProcessStartInfo psi)
    {
        var drop = new List<string>();
        foreach (string k in psi.Environment.Keys)
        {
            foreach (string prefix in EnvPrefixes)
            {
                if (k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    drop.Add(k);
                    break;
                }
            }
        }
        foreach (string k in drop) psi.Environment.Remove(k);
        psi.Environment["AGY_CLI_DISABLE_AUTO_UPDATE"] = "true";
    }

    /// One look at the signed-in Antigravity CLI account. A third-party bucket alone is not a Gemini allowance.
    public static async Task<UsageLookup> Ask(string cli, AiAccount account)
    {
        _ = account;
        var psi = OneShot.Psi(cli);
        CleanEnvironment(psi);
        psi.ArgumentList.Add("usage");
        psi.ArgumentList.Add("--json");
        var (code, output, error) = await OneShot.RunCli(psi, "", CancellationToken.None);
        var limits = Parse(output);
        if (code == 0 && limits.Exists(l => l.Model is null))
            return new UsageLookup(new UsageAccount("Gemini", null, limits, DateTime.Now));
        var missed = UsageLookup.Failed(error + " " + output);
        Log.Write($"ai usage: antigravity gave no limits (exit {code}, signed out {missed.SignedOut}, timeout {error == AiErrors.TimedOut})");
        return missed;
    }

    /// Parses `agy usage --json` output into Bloom's limits: Gemini's 5-hour session and weekly limit, then each
    /// non-Gemini group's 5-hour and weekly limits (with `Model` set). Returns an empty list on invalid JSON or
    /// non-SUCCESS status.
    internal static List<UsageLimit> Parse(string output)
    {
        if (string.IsNullOrWhiteSpace(output)) return [];
        try
        {
            using var doc = JsonDocument.Parse(output);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return [];
            if (root.TryGetProperty("status", out var status) && status.ValueKind == JsonValueKind.String
                && !string.Equals(status.GetString(), "SUCCESS", StringComparison.OrdinalIgnoreCase))
                return [];
            if (!root.TryGetProperty("command", out var cmd) || cmd.ValueKind != JsonValueKind.Object
                || !cmd.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object
                || !data.TryGetProperty("groups", out var groups) || groups.ValueKind != JsonValueKind.Array)
                return [];

            int primaryIndex = -1, firstWithBuckets = -1, index = 0;
            foreach (var g in groups.EnumerateArray())
            {
                if (g.ValueKind == JsonValueKind.Object && g.TryGetProperty("buckets", out var b) && b.ValueKind == JsonValueKind.Array && b.GetArrayLength() > 0)
                {
                    // Older versions can leave the primary group unnamed. The Claude/GPT pool is never it.
                    if (firstWithBuckets < 0 && !IsThirdParty(g, b)) firstWithBuckets = index;
                    if (IsPrimaryGroup(g, b))
                    {
                        primaryIndex = index;
                        break;
                    }
                }
                index++;
            }
            if (primaryIndex < 0) primaryIndex = firstWithBuckets;
            if (primaryIndex < 0) return [];

            UsageLimit? session = null, week = null;
            var extras = new List<UsageLimit>();
            var seenModels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            index = 0;
            foreach (var g in groups.EnumerateArray())
            {
                bool primary = index++ == primaryIndex;
                if (g.ValueKind != JsonValueKind.Object || !g.TryGetProperty("buckets", out var buckets) || buckets.ValueKind != JsonValueKind.Array) continue;
                string groupName = g.TryGetProperty("name", out var gn) && gn.ValueKind == JsonValueKind.String ? gn.GetString() ?? "" : "";
                if (primary)
                {
                    foreach (var b in buckets.EnumerateArray())
                    {
                        if (!TryBucket(b, out string id, out string window, out double used, out DateTime? resets)) continue;
                        if (window.Equals("5h", StringComparison.OrdinalIgnoreCase) || id.EndsWith("-5h", StringComparison.OrdinalIgnoreCase))
                            session ??= Session(used, resets);
                        else if (window.Equals("weekly", StringComparison.OrdinalIgnoreCase) || id.EndsWith("-weekly", StringComparison.OrdinalIgnoreCase))
                            week ??= Week(used, resets);
                    }
                    continue;
                }

                string model = GroupModelName(groupName);
                if (model.Length == 0 || !seenModels.Add(model)) continue;
                UsageLimit? modelSession = null, modelWeek = null;
                foreach (var b in buckets.EnumerateArray())
                {
                    if (!TryBucket(b, out string id, out string window, out double used, out DateTime? resets)) continue;
                    if (window.Equals("5h", StringComparison.OrdinalIgnoreCase) || id.EndsWith("-5h", StringComparison.OrdinalIgnoreCase))
                        modelSession ??= Session(used, resets, model);
                    else if (window.Equals("weekly", StringComparison.OrdinalIgnoreCase) || id.EndsWith("-weekly", StringComparison.OrdinalIgnoreCase))
                        modelWeek ??= Week(used, resets, model);
                }
                if (modelSession is not null) extras.Add(modelSession);
                if (modelWeek is not null) extras.Add(modelWeek);
            }

            var list = new List<UsageLimit>(2 + extras.Count);
            if (session is not null) list.Add(session);
            if (week is not null) list.Add(week);
            list.AddRange(extras);
            return list;
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// A 5-hour row: Gemini's own (`model` null) or a group's. T3's Antigravity windows (T3OtherPc) use the same rows.
    internal static UsageLimit Session(double used, DateTime? resets, string? model = null) => model is null
        ? new UsageLimit(Tr("5시간", "5-hour"), used, resets, UsageLimit.SessionMins)
        : new UsageLimit(Tr($"{model} 5시간", $"{model} 5-hour"), used, resets, UsageLimit.SessionMins, model);

    /// A weekly row: Gemini's own (`model` null) or a group's.
    internal static UsageLimit Week(double used, DateTime? resets, string? model = null) => model is null
        ? new UsageLimit(Tr("주간", "Weekly"), used, resets, UsageLimit.WeekMins)
        : new UsageLimit(Tr($"{model} 주간", $"{model} Weekly"), used, resets, UsageLimit.WeekMins, model);

    private static bool IsPrimaryGroup(JsonElement group, JsonElement buckets)
    {
        if (group.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String
            && (name.GetString() ?? "").Contains("gemini", StringComparison.OrdinalIgnoreCase))
            return true;
        foreach (var b in buckets.EnumerateArray())
        {
            if (b.ValueKind == JsonValueKind.Object && b.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String
                && (id.GetString() ?? "").StartsWith("gemini-", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static bool IsThirdParty(JsonElement group, JsonElement buckets)
    {
        string name = ApiJson.Str(group, "name");
        if (name.Contains("claude", StringComparison.OrdinalIgnoreCase) || name.Contains("gpt", StringComparison.OrdinalIgnoreCase)) return true;
        foreach (var bucket in buckets.EnumerateArray())
            if (ApiJson.Str(bucket, "id").StartsWith("3p-", StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static bool TryBucket(JsonElement b, out string id, out string window, out double used, out DateTime? resets)
    {
        id = "";
        window = "";
        used = 0;
        resets = null;
        if (b.ValueKind != JsonValueKind.Object) return false;
        if (!b.TryGetProperty("remaining_fraction", out var frac) || frac.ValueKind != JsonValueKind.Number || !frac.TryGetDouble(out double remaining) || !double.IsFinite(remaining))
            return false;
        id = b.TryGetProperty("id", out var idProp) && idProp.ValueKind == JsonValueKind.String ? idProp.GetString() ?? "" : "";
        window = b.TryGetProperty("window", out var wProp) && wProp.ValueKind == JsonValueKind.String ? wProp.GetString() ?? "" : "";
        string? resetText = b.TryGetProperty("reset_time", out var rProp) && rProp.ValueKind == JsonValueKind.String ? rProp.GetString() : null;
        used = UsedPercent(remaining);
        resets = ParseReset(resetText);
        return true;
    }

    private static double UsedPercent(double remainingFraction) =>
        Math.Round(Math.Clamp((1.0 - remainingFraction) * 100.0, 0, 100), 1);

    private static DateTime? ParseReset(string? text) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dto) && dto.Year > 1970
            ? dto.LocalDateTime
            : null;

    private static string GroupModelName(string name)
    {
        string s = name.Trim();
        if (s.Contains("claude", StringComparison.OrdinalIgnoreCase) && s.Contains("gpt", StringComparison.OrdinalIgnoreCase))
            return ThirdPartyModel;
        if (s.EndsWith(" models", StringComparison.OrdinalIgnoreCase))
            s = s[..^" models".Length].Trim();
        return s;
    }
}
