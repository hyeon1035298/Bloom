using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Bloom.App;
using Bloom.Core;

namespace Bloom.Ai;

/// T3Chats: a thread's own settings changed in T3 (its title; pinned, settled, archived; the model and reasoning level it
/// runs on) and what T3 can run (its catalog, for the model menu). Each change answers as a T3Agent.Sent: Ok with How
/// the change made, else How why not (t3-off, failed, view-only…; ManageNote words it), and on success the list and
/// the open chat show it at once and the list is read again.
internal sealed partial class T3Chats
{
    /// What Organize does (t3_thread_organize's actions, without snooze and mark_unread: the window has no place for them).
    internal static readonly string[] OrganizeActions = { "pin", "unpin", "settle", "unsettle", "archive", "unarchive" };

    /// What T3 can run, as last read (Capabilities); null until then, or when T3 doesn't let Bloom read it.
    public T3Catalog? Catalog { get; private set; }

    /// What T3 can run: read once and kept (`fresh`: read again). T3 lists a short list per instance; `search` (a model
    /// id or words) asks for more and adds what it finds. The catalog as it is after (null: never read).
    public async Task<T3Catalog?> Capabilities(bool fresh = false, string? search = null)
    {
        if (shutdown) return Catalog;
        if (search is not null && Catalog is null) await Capabilities();
        else if (search is null && Catalog is not null && !fresh) return Catalog;
        var args = new JsonObject();
        if (search is not null) args["search"] = search;
        var got = await Link.Look("capabilities", "orchestrator_capabilities", args, life.Token);
        if (shutdown || got.Node is not { } node) return Catalog;
        var read = T3Wire.Catalog(node);
        Catalog = search is null || Catalog is null ? read : Catalog.With(read);
        return Catalog;
    }

    /// The reasoning level `modelId` (a T3 model id) takes: its option's id, its levels and the one `t` runs with (when
    /// `t` is on that model; else T3's default). From the catalog; without it (not read, or the model not in its short
    /// list) only the level the thread's own setup names, as its only one. Null when neither says.
    public T3Effort? EffortsFor(string modelId, ChatThread? t = null)
    {
        if (AiModels.T3Parts(modelId) is not { } p) return null;
        var r = t?.T3;
        string? current = t is not null && t.Model == modelId ? r?.Effort : null;
        if (Catalog?.Find(p.Instance, p.Model) is { } model && T3Catalog.EffortOf(model) is { } option)
            return new T3Effort(option.Id, option.Values, current ?? option.Default);
        if (current is not null && r?.Options is { } held && HeldEffort(held) is { } level) return new T3Effort(level.Id, new[] { level.Value }, level.Value);
        return null;
    }

    /// The reasoning level among a model's options (`[{id, value}]`): the first of T3Catalog.EffortIds there.
    internal static (string Id, string Value)? HeldEffort(JsonArray options)
    {
        foreach (string id in T3Catalog.EffortIds)
            if (T3Wire.OptionValue(options, id) is { } value) return (id, value);
        return null;
    }

    /// The model and options an opened thread runs with (a t3_thread_configure read), onto its chat; the catalog read
    /// with it the first time. Skipped when the lane is out: the next chat opened reads its own.
    private async Task ReadSetup(ChatThread t)
    {
        if (t.T3?.ThreadId is not { } id) return;
        if (Catalog is null) _ = Capabilities();
        var got = await Link.Look("setup", "t3_thread_configure", new JsonObject { ["threadId"] = id }, life.Token);
        if (shutdown || got.Node is not { } node || T3Wire.Setup(node) is not { } setup) return;
        Take(t, setup.Instance, setup.Model, setup.Options);
        updated(t);
    }

    private static void Take(ChatThread t, string instance, string model, JsonArray options)
    {
        if (instance.Length > 0) t.Model = AiModels.T3(instance, model);
        t.T3!.Options = options;
        t.T3.Effort = HeldEffort(options)?.Value;
    }

    /// The model (`modelId`, a T3 model id) and reasoning level (`effort`, one of EffortsFor's; null: as it is on the
    /// same model, else the new model's default) `t` runs on. A new chat keeps them for its launch (the model also as
    /// the next new chat's, as SetModel). A thread's other options stay while its model does (fast mode, say); T3
    /// changes no permission mode through this (it keeps the thread's runtime and interaction modes). A thread that is
    /// working takes it from its next turn: NextTurn says so. Not on Antigravity (view-only), nor a level the model
    /// doesn't take (no-effort when it takes none known, bad-effort when not that one).
    public async Task<(T3Agent.Sent Sent, bool NextTurn)> Configure(ChatThread t, string modelId, string? effort)
    {
        if (shutdown || t.T3 is not { } r) return (new(false, "failed"), false);
        if (AiModels.T3Parts(modelId) is not { } p) return (new(false, "no-model"), false);
        if (r.ViewOnly || T3Threads.AntigravityModel(modelId)) return (new(false, T3Agent.ViewOnly), false);
        if (r.ThreadId is not { } id)
        {
            if (effort is not null)
            {
                // the launch sends the level under the catalog's option id: without it the level couldn't go
                if (EffortsFor(modelId) is not { } offer) return (new(false, "no-effort"), false);
                if (!offer.Values.Contains(effort)) return (new(false, "bad-effort"), false);
            }
            t.Model = modelId;
            r.Effort = effort;
            Settings.Current.T3Pick = modelId;
            Settings.Save();
            updated(t);
            return (new(true, "configured"), false);
        }

        // what it runs with now, so the options it keeps are T3's and not a stale read
        string heldModel = t.Model;
        JsonArray? held = r.Options;
        var read = await Link.Act("t3_thread_configure", new JsonObject { ["threadId"] = id }, life.Token);
        if (shutdown) return (new(false, "failed"), false);
        if (read.Node is { } node && T3Wire.Setup(node) is { } now)
        {
            heldModel = AiModels.T3(now.Instance, now.Model);
            held = now.Options;
        }
        bool same = heldModel == modelId;
        string? effortId = null;
        if (effort is not null)
        {
            var offer = EffortsFor(modelId);
            effortId = offer?.OptionId ?? (same && held is not null ? HeldEffort(held)?.Id : null);
            if (effortId is null) return (new(false, "no-effort"), false);
            if (offer is { Values.Count: > 1 } && !offer.Values.Contains(effort)) return (new(false, "bad-effort"), false);
        }
        var options = ConfigureOptions(same ? held : null, effortId, effort);
        var got = await Link.Act("t3_thread_configure", ConfigureArgs(id, p.Instance, p.Model, options), life.Token);
        if (shutdown) return (new(false, "failed"), false);
        if (got.Node is null) return (new(false, got.Why), false);
        Take(t, p.Instance, p.Model, options);
        int at = Rows.FindIndex(x => x.Id == id);
        if (at >= 0)
        {
            Rows[at] = Rows[at] with { Instance = p.Instance, Model = p.Model };
            ListChanged?.Invoke();
        }
        updated(t);
        return (new(true, "configured"), r.Active);
    }

    /// The options a configure sends: those `held` (the thread's own, when it stays on its model; null otherwise: the new
    /// model's defaults), with the level `effort` (its option `effortId`) over them.
    internal static JsonArray ConfigureOptions(JsonArray? held, string? effortId, string? effort)
    {
        var options = T3Wire.Options(held);
        return effortId is not null && effort is not null ? T3Wire.WithOption(options, effortId, effort) : options;
    }

    /// t3_thread_configure's arguments setting a thread's model and its options (none sent when there are none: T3's
    /// defaults). No permission mode goes with it: configure leaves them as the thread has them.
    internal static JsonObject ConfigureArgs(string threadId, string instance, string model, JsonArray? options)
    {
        var selection = new JsonObject { ["instanceId"] = instance, ["model"] = model };
        if (options is { Count: > 0 }) selection["options"] = options.DeepClone();
        return new JsonObject { ["threadId"] = threadId, ["modelSelection"] = selection };
    }

    /// The thread named `title` in T3 (trimmed; none: no-title). Ok's How: renamed.
    public Task<T3Agent.Sent> Rename(string threadId, string title)
    {
        string name = title.Trim();
        if (name.Length == 0) return Task.FromResult(new T3Agent.Sent(false, "no-title"));
        return Manage(threadId, "t3_thread_update", RenameArgs(threadId, name, Guid.NewGuid().ToString()), _ => "renamed",
            row => row with { Title = name }, t => t.Title = name);
    }

    internal static JsonObject RenameArgs(string threadId, string title, string clientRequestId) =>
        new() { ["threadId"] = threadId, ["action"] = "rename", ["title"] = title, ["clientRequestId"] = clientRequestId };

    /// The thread pinned (first in its project), unpinned, settled (shown faint), unsettled, archived (out of the list)
    /// or unarchived (back in it, when the list is read again): `action`, one of OrganizeActions. Ok's How: the action,
    /// or settle-later when T3 settles it once its turn ends.
    public Task<T3Agent.Sent> Organize(string threadId, string action)
    {
        if (Array.IndexOf(OrganizeActions, action) < 0) return Task.FromResult(new T3Agent.Sent(false, "failed"));
        return Manage(threadId, "t3_thread_organize", OrganizeArgs(threadId, action),
            answer => action == "settle" && answer["settlesWhenTurnEnds"]?.GetValueKind() == System.Text.Json.JsonValueKind.True ? "settle-later" : action,
            // T3 takes a pinned thread out of the settled ones (seen on T3 Code 0.1.13): the list shows it so at once
            row => action switch
            {
                "pin" => row with { Pinned = true, Settled = false },
                "unpin" => row with { Pinned = false },
                "settle" or "unsettle" => row with { Settled = action == "settle" },
                "archive" => null,
                _ => row,
            },
            t =>
            {
                if (action is "pin" or "unpin") t.T3!.Pinned = action == "pin";
                if (action is "settle" or "unsettle" or "pin") t.T3!.Settled = action == "settle";
            });
    }

    internal static JsonObject OrganizeArgs(string threadId, string action) => new() { ["threadId"] = threadId, ["action"] = action };

    /// One change of a thread in T3: on success its list row becomes `row`'s (null: it leaves the list), its open chat
    /// takes `chat`, and the list is read again. How comes from T3's answer (`how`).
    private async Task<T3Agent.Sent> Manage(string threadId, string tool, JsonObject args, Func<JsonNode, string> how, Func<T3Row, T3Row?> row, Action<ChatThread> chat)
    {
        if (shutdown) return new(false, "failed");
        var got = await Link.Act(tool, args, life.Token);
        if (shutdown) return new(false, "failed");
        if (got.Node is not { } answer) return new(false, got.Why);
        string done = how(answer);
        int at = Rows.FindIndex(x => x.Id == threadId);
        if (at >= 0 && done != "settle-later")
        {
            if (row(Rows[at]) is { } changed) Rows[at] = changed;
            else Rows.RemoveAt(at);
        }
        if (chats.TryGetValue(threadId, out var t) && done != "settle-later")
        {
            chat(t);
            updated(t);
        }
        ListChanged?.Invoke();
        _ = Refresh();
        return new(true, done);
    }

    /// Why a change of a thread (Rename, Organize, Configure) didn't go, as a short note says it; "" for one that went.
    public static string ManageNote(T3Agent.Sent sent) => sent.Ok ? "" : sent.How switch
    {
        "t3-off" => Tr("T3가 꺼져 있어 바꾸지 못했습니다", "Could not change it because T3 is not running"),
        T3Agent.ViewOnly => T3Threads.ViewOnlyNote,
        T3Agent.Unchecked => T3Threads.UncheckedNote,
        _ => Tr("T3에서 바꾸지 못했습니다", "T3 could not make the change"),
    };
}
