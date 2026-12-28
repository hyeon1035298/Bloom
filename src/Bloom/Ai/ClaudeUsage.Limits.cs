using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;

namespace Bloom.Ai;

/// The limits alone, asked with one control request. The text of `/usage` also tells what used them up, and for that
/// Claude Code reads every transcript of the last seven days again: gigabytes at each look, and on a busy PC longer than
/// Bloom waits.
internal static partial class ClaudeUsage
{
    private const string RequestId = "bloom-usage";

    internal const string Request = "{\"type\":\"control_request\",\"request_id\":\"" + RequestId + "\",\"request\":{\"subtype\":\"get_usage\",\"skip_behaviors\":true}}\n";

    private static readonly string[] RequestArgs = ["-p", "--input-format", "stream-json", "--output-format", "stream-json", "--verbose"];

    /// The limits in the CLI's answer to Request, as Parse gives them (none: it has a plan and could not read them now).
    /// Null when `/usage` has to be asked: a Claude Code that doesn't know the request, or a sign-in without a plan's limits.
    internal static List<UsageLimit>? Limits(string output)
    {
        foreach (string line in output.Split('\n'))
        {
            if (!line.StartsWith('{') || !line.Contains(RequestId, StringComparison.Ordinal)) continue;
            try
            {
                using var doc = JsonDocument.Parse(line);
                if (!doc.RootElement.TryGetProperty("response", out var reply) || ApiJson.Str(reply, "request_id") != RequestId
                    || !reply.TryGetProperty("response", out var answer) || answer.ValueKind != JsonValueKind.Object || !ApiJson.True(answer, "rate_limits_available"))
                    return null;
                return answer.TryGetProperty("rate_limits", out var limits) && limits.ValueKind == JsonValueKind.Object ? Read(limits) : [];
            }
            catch (JsonException)
            {
                /* a log line that names the request */
            }
        }
        return null;
    }

    private static List<UsageLimit> Read(JsonElement limits)
    {
        var list = new List<UsageLimit>();
        void Add(JsonElement window, string title, int mins, string? model = null)
        {
            if (window.ValueKind != JsonValueKind.Object || !window.TryGetProperty("utilization", out var v) || v.ValueKind != JsonValueKind.Number
                || !v.TryGetDouble(out double used) || !double.IsFinite(used)) return;
            DateTime? resets = DateTimeOffset.TryParse(ApiJson.Str(window, "resets_at"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var at) ? at.LocalDateTime : null;
            list.Add(new UsageLimit(title, Math.Clamp(used, 0, 100), resets, mins, model));
        }
        if (limits.TryGetProperty("five_hour", out var session)) Add(session, SessionTitle, UsageLimit.SessionMins);
        if (limits.TryGetProperty("seven_day", out var week)) Add(week, WeekTitle, UsageLimit.WeekMins);
        if (limits.TryGetProperty("model_scoped", out var models) && models.ValueKind == JsonValueKind.Array)
            foreach (var m in models.EnumerateArray())
                if (ApiJson.Str(m, "display_name") is { Length: > 0 } model) Add(m, ModelTitle(model), UsageLimit.WeekMins, model);
        return list;
    }

    private static string SessionTitle => Tr("5시간", "5-hour");
    private static string WeekTitle => Tr("주간", "Weekly");
    private static string ModelTitle(string model) => Tr($"{model} 주간", $"{model} Weekly");
}
