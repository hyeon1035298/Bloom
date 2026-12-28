using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Bloom.Ai;

/// A thread in T3's list (t3_thread_list, or the `thread` of a t3_thread_read): its project, title and status, the
/// provider instance and model it runs on, when it last changed, whether it is settled (marked done in T3), how many
/// requests wait on the user (0 when the list doesn't say), and whether T3 pins it (first in its project) or keeps it
/// archived (not listed).
internal sealed record T3Row(string Id, string? ProjectId, string Title, string Status, string Instance, string Model, DateTime Updated, bool Settled, int Pending, bool Pinned = false, bool Archived = false, string? LatestRunId = null)
{
    /// T3 has a turn of it going or about to (it reads on, and a send steers it).
    public bool Active => T3Wire.ActiveStatus(Status);

    /// It waits for the user: an answer, or a yes to something it wants to do.
    public bool Waits => Pending > 0 || Status == "waiting";
}

/// A project (folder) T3 keeps: its name, its folder, and the model new threads in it start with (null: T3's own).
internal sealed record T3Project(string Id, string Title, string? Root, string? Instance, string? Model, JsonNode? Options);

/// One item of a thread (a message, a tool call, a note), at its position; `Done` once T3 has finished writing it.
internal sealed record T3Item(int Position, string Id, string Type, string Status, string Text, string? Title, bool Truncated, int? NextTextOffset = null, string? RunId = null)
{
    public bool Done => T3Wire.DoneStatus(Status);

    /// When T3 last wrote it (UTC).
    public DateTime? Updated { get; init; }

    /// A command's line, and whether it has written anything yet.
    public string? Command { get; init; }
    public bool Wrote { get; init; }

    /// A checkpoint's files (T3Mirror reads them once, off its text).
    public ChangedFiles? Changed { get; init; }
}

/// A page of t3_thread_read: the thread as it is now, the items (in position order), the position to read on from,
/// whether there is more after it, and the position before the page (for older ones).
internal sealed record T3Page(T3Row? Thread, List<T3Item> Items, int? Next, bool More, int? Earlier)
{
    public IReadOnlySet<string>? StoppedRuns { get; init; }
    public IReadOnlySet<string>? FailedRuns { get; init; }

    // A new prompt can be visible while the thread still reports the previous run's stop. For a tail read
    // with both ids, only trust a final status once the thread and the newest item refer to the same run.
    public bool RunMismatch => !More && Thread is { Active: false, LatestRunId: { Length: > 0 } latest } &&
        Items.Count > 0 && Items[^1].RunId is { Length: > 0 } last && latest != last;
}

/// T3's answers to its agent tools, read as Bloom uses them. Nothing here talks to T3 (T3Agent does).
internal static class T3Wire
{
    /// A thread status of T3's while a turn of it runs, waits on the user, or is about to start.
    public static bool ActiveStatus(string status) => status is "preparing" or "queued" or "starting" or "running" or "waiting";

    public static bool StoppedStatus(string status) => status is "interrupted" or "cancelled" or "canceled" or "stopped";

    /// An item status that means T3 has finished writing it (anything else is still being written).
    public static bool DoneStatus(string status) => StoppedStatus(status) || status is "completed" or "failed" or "declined" or "error" or "rolled_back";

    /// t3_thread_list: the threads Bloom lists (not a subagent's, not archived, not snoozed) and the cursor of the page after.
    public static (List<T3Row> Rows, int? Next) List(JsonNode answer)
    {
        var rows = new List<T3Row>();
        if (answer["threads"] is JsonArray threads)
            foreach (var t in threads)
                if (t is JsonObject o && Shown(o) && Row(o) is { } row) rows.Add(row);
        return (rows, Int(answer["nextCursor"]));
    }

    /// A thread Bloom lists: a top-level one (T3 lists a subagent's even when asked not to, through `parentThreadId`
    /// or `relationshipToParent`), neither archived nor snoozed.
    internal static bool Shown(JsonObject thread) =>
        Str(thread["parentThreadId"]) is null && Str(thread["relationshipToParent"]) is not "subagent" && !Archived(thread) && !True(thread["snoozed"]);

    /// T3 keeps the thread archived: `archived` in a read, `archivedAt` where an answer names it.
    private static bool Archived(JsonObject thread) => True(thread["archived"]) || Str(thread["archivedAt"]) is not null;

    public static T3Row? Row(JsonNode? thread)
    {
        if (thread is not JsonObject o || Str(o["threadId"]) is not { Length: > 0 } id) return null;
        return new T3Row(id, Str(o["projectId"]), Str(o["title"]) ?? "", Str(o["status"]) ?? "idle", Str(o["providerInstanceId"]) ?? "", Str(o["model"]) ?? "",
            Time(o["updatedAt"]) ?? Time(o["createdAt"]) ?? DateTime.MinValue, True(o["settled"]), Int(o["pendingRequestCount"]) ?? 0, True(o["pinned"]), Archived(o), Str(o["latestRunId"]));
    }

    /// t3_thread_read: the thread and a page of its items, in position order.
    public static T3Page Read(JsonNode answer)
    {
        var items = new List<T3Item>();
        if (answer["items"] is JsonArray list)
            foreach (var i in list)
            {
                if (i is not JsonObject o || Int(o["position"]) is not { } position || Str(o["itemId"]) is not { Length: > 0 } id) continue;
                items.Add(new T3Item(position, id, Str(o["type"]) ?? "", Str(o["status"]) ?? "", Str(o["text"]) ?? "", Str(o["title"]), True(o["textTruncated"]), Int(o["nextTextOffset"]), Str(o["runId"]))
                {
                    Updated = Time(o["updatedAt"]),
                    Command = Str(o["commandInput"]),
                    Wrote = Str(o["commandOutput"]) is not null,
                });
            }
        items.Sort((a, b) => a.Position.CompareTo(b.Position));
        HashSet<string>? stopped = null, failed = null;
        if (answer["recentRuns"] is JsonArray runs)
            foreach (var run in runs)
                if (run is JsonObject r && Str(r["runId"]) is { Length: > 0 } id)
                {
                    string status = Str(r["status"]) ?? "";
                    if (StoppedStatus(status)) (stopped ??= new(StringComparer.Ordinal)).Add(id);
                    else if (status is "failed" or "error" or "declined" or "rolled_back") (failed ??= new(StringComparer.Ordinal)).Add(id);
                }
        return new T3Page(Row(answer["thread"]), items, Int(answer["nextPosition"]), True(answer["hasMore"]), Int(answer["earlierPosition"]))
        {
            StoppedRuns = stopped,
            FailedRuns = failed,
        };
    }

    /// t3_project_list: the projects (not archived nor deleted) and the cursor of the page after.
    public static (List<T3Project> Projects, int? Next) Projects(JsonNode answer)
    {
        var list = new List<T3Project>();
        if (answer["projects"] is JsonArray projects)
            foreach (var p in projects)
            {
                if (p is not JsonObject o || Str(o["id"]) is not { Length: > 0 } id || Str(o["archivedAt"]) is not null || Str(o["deletedAt"]) is not null) continue;
                var model = o["defaultModelSelection"] as JsonObject;
                list.Add(new T3Project(id, Str(o["title"]) ?? id, Str(o["workspaceRoot"]), Str(model?["instanceId"]), Str(model?["model"]), model?["options"]?.DeepClone()));
            }
        return (list, Int(answer["nextCursor"]));
    }

    /// The id of the thread t3_thread_launch made (`threadId`, or the `thread` it gives back); null when it names none.
    public static string? Launched(JsonNode answer) => Str(answer["threadId"]) ?? Str(answer["thread"]?["threadId"]) ?? Str(answer["id"]);

    /// t3_thread_configure read (no modelSelection asked): the provider instance, model and options the thread runs
    /// with; null when it names no model.
    public static (string Instance, string Model, JsonArray Options)? Setup(JsonNode answer) =>
        answer["modelSelection"] is JsonObject s && Str(s["model"]) is { } model
            ? (Str(s["instanceId"]) ?? Str(s["provider"]) ?? "", model, Options(s["options"]))
            : null;

    /// A model's options in the form T3 answers with, `[{id, value}]`; T3 also takes the older `{id: value}`, read the same.
    public static JsonArray Options(JsonNode? options)
    {
        var list = new JsonArray();
        if (options is JsonArray array)
        {
            foreach (var o in array)
                if (o is JsonObject one && Str(one["id"]) is { } id) list.Add(new JsonObject { ["id"] = id, ["value"] = one["value"]?.DeepClone() });
        }
        else if (options is JsonObject named)
            foreach (var (id, value) in named) list.Add(new JsonObject { ["id"] = id, ["value"] = value?.DeepClone() });
        return list;
    }

    /// The value of option `id` in `options` (Options' form) as text; null when it isn't there.
    public static string? OptionValue(JsonArray? options, string id) =>
        options?.OfType<JsonObject>().FirstOrDefault(o => Str(o["id"]) == id)?["value"] is JsonValue v ? Text(v) : null;

    /// `options` with option `id` set to `value` (added at the end when it isn't there), the rest as they were.
    public static JsonArray WithOption(JsonArray? options, string id, JsonNode value)
    {
        var list = new JsonArray();
        bool set = false;
        foreach (var o in options?.OfType<JsonObject>() ?? [])
        {
            if (Str(o["id"]) != id) list.Add(o.DeepClone());
            else if (!set)
            {
                list.Add(new JsonObject { ["id"] = id, ["value"] = value.DeepClone() });
                set = true;
            }
        }
        if (!set) list.Add(new JsonObject { ["id"] = id, ["value"] = value.DeepClone() });
        return list;
    }

    /// Only choices made in the picker override the current project's or thread's options.
    public static JsonArray Overlay(JsonArray? options, JsonArray? changes)
    {
        var result = Options(options);
        foreach (var entry in changes?.OfType<JsonObject>() ?? [])
            if (Str(entry["id"]) is { } id && entry["value"] is JsonValue value)
                result = WithOption(result, id, value);
        return result;
    }

    /// orchestrator_capabilities: T3's provider instances, each with its models and their options.
    public static T3Catalog Catalog(JsonNode answer)
    {
        var providers = new List<T3Provider>();
        if (answer["providers"] is JsonArray list)
            foreach (var p in list)
            {
                if (p is not JsonObject o || Str(o["providerInstanceId"]) is not { } instance) continue;
                var models = new List<T3CatalogModel>();
                if (o["models"] is JsonArray ms)
                    foreach (var m in ms)
                        if (m is JsonObject mo && Str(mo["id"]) is { } id)
                            models.Add(new T3CatalogModel(id, Str(mo["label"]), CatalogOptions(mo["options"], Str(o["driverKind"])), True(mo["favorite"])));
                // T3 names a provider instance turned off in its settings by a constraint, not by a field of its own
                bool off = o["constraints"] is JsonArray c && c.Any(x => Str(x)?.Contains("disabled", StringComparison.OrdinalIgnoreCase) == true);
                providers.Add(new T3Provider(instance, Str(o["driverKind"]) ?? "", Str(o["displayName"]) ?? instance, !off, models, Int(o["omittedModels"]) ?? 0));
            }
        return new T3Catalog(providers);
    }

    private static List<T3Option> CatalogOptions(JsonNode? options, string? driver)
    {
        var list = new List<T3Option>();
        if (options is not JsonArray array) return list;
        foreach (var o in array)
        {
            if (o is not JsonObject one || Str(one["id"]) is not { } id) continue;
            var values = one["values"] is JsonArray vs ? vs.OfType<JsonValue>().Select(Text).OfType<string>().ToList() : new List<string>();
            // Claude's one-turn keyword isn't a persistent effort choice in Bloom.
            if (driver == "claudeAgent" && id == "effort") values.Remove("ultrathink");
            bool boolean = one["values"] is JsonArray { Count: > 0 } choices &&
                choices.All(v => v?.GetValueKind() is JsonValueKind.True or JsonValueKind.False);
            string? fallback = one["default"] is JsonValue d ? Text(d) : null;
            list.Add(new T3Option(id, values, fallback == "ultrathink" && driver == "claudeAgent" ? null : fallback, boolean));
        }
        return list;
    }

    /// t3_attachment_prepare_upload: the upload's id and the path on T3's own address its bytes go to; null when T3
    /// named no id, or a path that isn't its upload route (its `uploadUrl` is never used: the bytes go to T3 alone).
    public static (string Id, string Path)? Ticket(JsonNode answer) =>
        Str(answer["attachmentId"]) is { } id && Str(answer["relativeUrl"]) is { } path && UploadPath(path) ? (id, path) : null;

    /// T3's upload route with one token after it (letters, digits, `_ - .`), nothing more.
    internal static bool UploadPath(string path) =>
        path.StartsWith(UploadRoute, StringComparison.Ordinal) && path.Length > UploadRoute.Length && !path.Contains("..", StringComparison.Ordinal)
        && path[UploadRoute.Length..].All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.');

    private const string UploadRoute = "/api/attachments/upload/";

    /// t3_thread_send_attachments: the status of the run the message went to ("queued": a turn after the one running).
    public static string? RunStatus(JsonNode answer) => Str(answer["status"]);

    private static bool True(JsonNode? n) => n?.GetValueKind() == JsonValueKind.True;

    /// A value as text: a string as it is, true/false and numbers as JSON writes them.
    private static string? Text(JsonValue v) => v.GetValueKind() switch
    {
        JsonValueKind.String => v.GetValue<string>(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Number => v.ToJsonString(),
        _ => null,
    };

    private static string? Str(JsonNode? n) => n is JsonValue v && v.TryGetValue(out string? s) && !string.IsNullOrEmpty(s) ? s : null;

    private static int? Int(JsonNode? n) => n is JsonValue v && v.TryGetValue(out int i) ? i : null;

    private static DateTime? Time(JsonNode? n) => Str(n) is { } s && DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t) ? t : null;
}
