using System;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using Bloom.Native;

namespace Bloom.Ai;

internal static partial class T3Threads
{
    // Match T3's native-id index expression. Only the active provider owns a thread now;
    // an old provider may still have the same session, even a later update.
    private const string TaskbarTargets = """
        select t.thread_id, t.active_provider_thread_id, t.provider_instance_id,
               p.driver, p.provider_instance_id, p.payload_json, t.payload_json
        from orchestration_v2_projection_provider_threads p
        cross join orchestration_v2_projection_threads t
            on t.thread_id = p.thread_id and t.active_provider_thread_id = p.provider_thread_id
        where (case when json_valid(p.payload_json) then json_extract(p.payload_json, '$.nativeThreadRef.nativeId') end) = ?1
          and t.deleted_at is null
        limit 2
        """;

    [GeneratedRegex(@"\A[A-Za-z][A-Za-z0-9_-]{0,63}\z")]
    private static partial Regex TaskbarInstanceId();

    internal sealed record TaskbarBinding(string Thread, string Provider, string Instance);

    /// The taskbar may act only on a unique current binding, never on a cached or approximate match.
    internal static TaskbarBinding? TaskbarThread(string source, string session)
    {
        string? driver = source switch { "claude" => "claudeAgent", "codex" => "codex", _ => null };
        if (driver is null || session is not { Length: 36 } || !Guid.TryParseExact(session, "D", out var id) ||
            id == Guid.Empty || !session.Equals(id.ToString("D"), StringComparison.OrdinalIgnoreCase)) return null;
        try
        {
            int matches = 0;
            TaskbarBinding? thread = null;
            state.Read(h => SystemSqlite.Each(h, TaskbarTargets, [session], (_, row) =>
            {
                if (++matches == 1) thread = TaskbarTarget(row, driver, session);
            }));
            return matches == 1 ? thread : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or
            DllNotFoundException or EntryPointNotFoundException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private static TaskbarBinding? TaskbarTarget(IntPtr row, string driver, string session)
    {
        string? thread = SystemSqlite.Text(row, 0), provider = SystemSqlite.Text(row, 1), instance = SystemSqlite.Text(row, 2);
        if (string.IsNullOrWhiteSpace(thread) || string.IsNullOrWhiteSpace(provider) ||
            instance is null || !TaskbarInstanceId().IsMatch(instance) || Antigravity(instance) ||
            SystemSqlite.Text(row, 3) != driver || SystemSqlite.Text(row, 4) != instance ||
            SystemSqlite.Text(row, 5) is not { } providerJson || SystemSqlite.Text(row, 6) is not { } threadJson) return null;

        // A projected id and its payload must agree, including a model change before the next run starts.
        var strict = new JsonDocumentOptions { AllowDuplicateProperties = false };
        using var p = JsonDocument.Parse(providerJson, strict);
        using var t = JsonDocument.Parse(threadJson, strict);
        var binding = p.RootElement;
        var app = t.RootElement;
        if (Text(binding, "id") != provider || Text(binding, "appThreadId") != thread ||
            Text(binding, "providerInstanceId") != instance || Text(binding, "driver") != driver ||
            !binding.TryGetProperty("nativeThreadRef", out var native) || Text(native, "strength") != "strong" ||
            Text(native, "driver") != driver || Text(native, "nativeId") != session ||
            Text(app, "id") != thread || Text(app, "activeProviderThreadId") != provider ||
            Text(app, "providerInstanceId") != instance || !app.TryGetProperty("modelSelection", out var model) ||
            Text(model, "instanceId") != instance || (app.TryGetProperty("deletedAt", out var deleted) && deleted.ValueKind != JsonValueKind.Null) ||
            (app.TryGetProperty("handoff", out var handoff) && Text(handoff, "state") is "departing" or "departed")) return null;

        // Only built-in instances default to the driver name. A custom one needs its actual driver.
        return (InstanceDriverOf(instance) ?? instance) == driver ? new TaskbarBinding(thread, provider, instance) : null;

        static string? Text(JsonElement o, string key) =>
            o.ValueKind == JsonValueKind.Object && o.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString() : null;
    }

    // Never interrupt whatever turn happens to be newest after a slow sign-in.
    internal static string? TaskbarRun(string thread)
    {
        const string query = """
            select run_id from orchestration_v2_projection_runs
            where thread_id = ?1 and status in ('preparing', 'starting', 'running', 'waiting')
            order by ordinal desc limit 2
            """;
        try
        {
            int matches = 0;
            string? run = null;
            state.Read(h => SystemSqlite.Each(h, query, [thread], (_, row) =>
            {
                if (++matches == 1) run = SystemSqlite.Text(row, 0);
            }));
            return matches == 1 && !string.IsNullOrWhiteSpace(run) ? run : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or
            DllNotFoundException or EntryPointNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }
}
