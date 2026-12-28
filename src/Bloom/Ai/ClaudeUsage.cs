using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.Ai;

/// Claude's plan usage from Claude Code itself: no model call, nothing counted against the plan, the login stays Claude
/// Code's. Its limits alone are asked first (Limits); where it can't give those, its `/usage`, whose text is read line by line.
internal static partial class ClaudeUsage
{
    // "Current session: 3% used · resets Oct 8, 12:29pm (Europe/London)"
    [GeneratedRegex(@"^(.+?):\s*(\d+(?:\.\d+)?)%\s*used(?:\s*[·•\-–]\s*resets?\s+(.+?))?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex UsageLine();

    [GeneratedRegex(@"current session|5[- ]?hour", RegexOptions.IgnoreCase)]
    private static partial Regex SessionName();

    [GeneratedRegex(@"^(?:([A-Za-z]{3})[a-z]*\.?\s+([0-9]{1,2}),?\s+)?([0-9]{1,2})(?::([0-9]{2}))?\s*(am|pm)?(?:\s*\(([^)]+)\))?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ResetTime();

    [GeneratedRegex(@"max_(\d+)x", RegexOptions.IgnoreCase)]
    private static partial Regex MaxTier();

    private static readonly string[] Months = { "jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec" };

    /// Claude Code's switches for the work a one-off `/usage` run has no need of. CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC
    /// stays out: with it set, Claude Code skips `/usage`'s live fetch and gives no limits on an uncached account.
    internal static readonly string[] QuietStart =
    [
        "DISABLE_AUTOUPDATER", "DISABLE_TELEMETRY", "DISABLE_ERROR_REPORTING", "CLAUDE_CODE_DISABLE_FEEDBACK_SURVEY",
    ];

    /// One look at one account.
    public static async Task<UsageLookup> Ask(string cli, AiAccount account)
    {
        var (code, output, error) = await Run(cli, account, RequestArgs, Request);
        string text = "";
        var limits = Limits(output);
        if (limits is null && error != AiErrors.TimedOut)
        {
            (code, output, error) = await Run(cli, account, ["-p", "/usage", "--output-format", "json"], "");
            text = Result(output);
            limits = Parse(text, DateTime.Now);
        }
        limits ??= [];
        if (limits.Exists(l => l.Model is null))
        {
            var (plan, email) = Account(account.Home);
            return new UsageLookup(new UsageAccount("Claude", plan, limits, DateTime.Now) { Who = email });
        }
        var missed = UsageLookup.Failed(text + " " + error);
        Log.Write($"ai usage: claude gave no limits (exit {code}, signed out {missed.SignedOut}, timeout {error == AiErrors.TimedOut})");
        return missed;
    }

    /// The CLI with `args` (no MCP servers, hooks or saved session: a look needs none of them). An added account's folder
    /// goes in as CLAUDE_CONFIG_DIR.
    private static Task<(int code, string output, string error)> Run(string cli, AiAccount account, string[] args, string input)
    {
        var psi = OneShot.Psi(cli);
        AiAccounts.UseHome(psi, "claude", account.Home);
        // a look every few minutes: the CLI's own update check, telemetry, error reports and surveys stay out of it
        foreach (string name in QuietStart) psi.Environment[name] = "1";
        foreach (string a in (string[])[.. args, "--no-session-persistence", "--strict-mcp-config", "--name", "Bloom", "--settings", "{\"disableAllHooks\":true}"])
            psi.ArgumentList.Add(a);
        return OneShot.RunCli(psi, input, CancellationToken.None);
    }

    /// A JSON result or plain text. A CLI warning can precede the one-line JSON envelope.
    internal static string Result(string output)
    {
        string text = output;
        int lastLine = output.AsSpan().TrimEnd().LastIndexOf('\n');
        if (lastLine >= 0 && output.AsSpan(lastLine + 1).TrimStart().StartsWith("{", StringComparison.Ordinal))
            text = output[(lastLine + 1)..];
        try
        {
            using var doc = JsonDocument.Parse(text);
            if (ApiJson.Str(doc.RootElement, "result") is { Length: > 0 } result) return result;
        }
        catch (JsonException)
        {
            /* not JSON: an error line, read as text */
        }
        return output;
    }

    [GeneratedRegex(@"\(([^)]+)\)")]
    private static partial Regex Parens();

    /// The 5-hour session, the all-models week, then each model's own week (Model set; only the usage file shows those).
    public static List<UsageLimit> Parse(string text, DateTime now)
    {
        UsageLimit? session = null, week = null;
        var models = new List<UsageLimit>();
        foreach (string raw in text.Split('\n'))
        {
            var m = UsageLine().Match(raw.Trim());
            if (!m.Success) continue;
            string name = m.Groups[1].Value;
            if (!double.TryParse(m.Groups[2].ValueSpan, CultureInfo.InvariantCulture, out double used) || !double.IsFinite(used)) continue;
            used = Math.Clamp(used, 0, 100);
            var resets = ParseReset(m.Groups[3].Success ? m.Groups[3].Value : null, now);
            if (SessionName().IsMatch(name)) session ??= new UsageLimit(SessionTitle, used, resets, UsageLimit.SessionMins);
            else if (IsAllModelsWeek(name)) week ??= new UsageLimit(WeekTitle, used, resets, UsageLimit.WeekMins);
            else if (name.Contains("week", StringComparison.OrdinalIgnoreCase) && Parens().Match(name) is { Success: true } p
                && p.Groups[1].Value.Trim() is { Length: > 0 } model && !models.Exists(x => x.Model!.Equals(model, StringComparison.OrdinalIgnoreCase)))
                models.Add(new UsageLimit(ModelTitle(model), used, resets, UsageLimit.WeekMins, model));
        }
        var list = new List<UsageLimit>(2 + models.Count);
        if (session is not null) list.Add(session);
        if (week is not null) list.Add(week);
        list.AddRange(models);
        return list;
    }

    /// "Current week" or "Current week (all models)"; "Current week (Fable)" is one model's week.
    private static bool IsAllModelsWeek(string name) => name.Contains("week", StringComparison.OrdinalIgnoreCase)
        && (!name.Contains('(') || name.Contains("all models", StringComparison.OrdinalIgnoreCase));

    /// Resolve a missing date or year on the CLI's clock before converting the reset to local time.
    public static DateTime? ParseReset(string? text, DateTime now)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var m = ResetTime().Match(text.Trim());
        if (!m.Success) return null;
        int hour = int.Parse(m.Groups[3].ValueSpan, CultureInfo.InvariantCulture);
        int minute = m.Groups[4].Success ? int.Parse(m.Groups[4].ValueSpan, CultureInfo.InvariantCulture) : 0;
        if (minute > 59) return null;
        if (m.Groups[5].Success)
        {
            if (hour is < 1 or > 12) return null;
            hour = hour % 12 + (m.Groups[5].Value.Equals("pm", StringComparison.OrdinalIgnoreCase) ? 12 : 0);
        }
        else if (hour > 23 || !m.Groups[4].Success) return null;

        var zone = m.Groups[6].Success && TimeZoneInfo.TryFindSystemTimeZoneById(m.Groups[6].Value, out var found) ? found : TimeZoneInfo.Local;
        now = TimeZoneInfo.ConvertTime(now, zone);
        var clock = new TimeSpan(hour, minute, 0);
        DateTime reset;
        if (!m.Groups[1].Success)
        {
            var today = now.Date + clock; // a bare time is the next one
            reset = today < now.AddMinutes(-1) ? today.AddDays(1) : today;
        }
        else
        {
            int month = Array.IndexOf(Months, m.Groups[1].Value.ToLowerInvariant()) + 1;
            int day = int.Parse(m.Groups[2].ValueSpan, CultureInfo.InvariantCulture);
            if (month == 0 || day < 1 || day > 31) return null;
            int year = now.Year;
            var candidate = new DateTime(year, month, 1).AddDays(day - 1) + clock;
            if (candidate < now.AddDays(-3)) year++;
            else if (month == 12 && now.Month == 1 && candidate.AddYears(-1) >= now.AddDays(-3)) year--;
            if (day > DateTime.DaysInMonth(year, month)) return null;
            reset = new DateTime(year, month, day) + clock;
        }
        if (zone.IsInvalidTime(reset)) return null;
        return TimeZoneInfo.ConvertTime(reset, zone, TimeZoneInfo.Local);
    }

    /// "Max", "Ultra", "Pro" … and the e-mail, from the account details Claude Code keeps beside its sign-in (not the login
    /// itself): ~/.claude.json for the default folder, <folder>\.claude.json for an added one.
    private static (string? plan, string? email) Account(string? home)
    {
        byte[]? json = null;
        try
        {
            // the default folder is the user's own CLAUDE_CONFIG_DIR when set (Claude Code keeps .claude.json in it), else ~
            home ??= Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is { Length: > 0 } dir ? dir : Paths.Home;
            json = Encoding.UTF8.GetBytes(File.ReadAllText(Path.Combine(home, ".claude.json")));
            var account = JsonPart.Property(json, "oauthAccount"u8);
            if (account.IsEmpty) return (null, null);
            using var doc = JsonDocument.Parse(account);
            var oa = doc.RootElement;
            return oa.ValueKind == JsonValueKind.Object ? (Plan(oa), Str(oa, "emailAddress")) : (null, null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return (null, null);
        }
        finally
        {
            // JsonDocument borrows rather than clears the input when parsing a slice.
            if (json is not null) Array.Clear(json);
        }
    }

    internal static string? Plan(JsonElement oa)
    {
        string tier = Str(oa, "userRateLimitTier") is { Length: > 0 } u ? u : Str(oa, "organizationRateLimitTier") ?? "";
        if (MaxTier().Match(tier) is { Success: true } x) return MaxName(x.Groups[1].Value);
        string type = Str(oa, "organizationType") ?? "";
        foreach (string plan in new[] { "Max", "Pro", "Team", "Enterprise" })
            if (type.Contains(plan, StringComparison.OrdinalIgnoreCase)) return plan;
        return null;
    }

    /// Claude's names since the Max plans were renamed: the old Max 5x is "Max", the old Max 20x "Ultra"; the sign-in
    /// still says max_5x / max_20x. Another multiple keeps its number.
    private static string MaxName(string times) => times switch { "5" => "Max", "20" => "Ultra", _ => $"Max {times}x" };

    private static string? Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
