using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.Ai;

/// The picker belongs to a conversation, not to an account. It changes no project defaults, credentials or permissions.
internal sealed partial class T3Chats
{
    internal bool CanPick(string model) => PickRefusal(model) is null;

    private string? PickRefusal(string model)
    {
        if (AiModels.T3Parts(model) is not { } p) return "no-model";
        var provider = Catalog?.Instance(p.Instance);
        if (provider?.ViewOnly ?? T3Threads.AntigravityInstance(p.Instance)) return T3Agent.ViewOnly;
        if (Catalog is not null && (provider is not { Enabled: true } || Catalog.Find(p.Instance, p.Model) is null)) return "no-model";
        return null;
    }

    /// A draft can open before the first list arrives. Don't replace a destination or model the user already chose.
    public void SyncDraft(ChatThread t)
    {
        if (!IsDraft(t) || recentAt == default) return;
        if (t.T3 is { } r && t.T3ProjectKey is null)
        {
            r.ProjectId = BloomChatProject().ProjectId;
            r.Scratch = r.ProjectId is null;
            if (!t.T3ModelPicked) t.Model = ModelFor(t) ?? t.Model;
        }
        if (t.T3 is null && t.Model == AiModels.T3Unset && BloomChatModel() is { } model) t.Model = model;
    }

    /// Keep the displayed destination with unsent input. A cold list's placeholder is not a choice of "No folder".
    internal void HoldProject(ChatThread t)
    {
        if (recentAt != default && t.T3ProjectKey is null && IsDraft(t)) t.T3ProjectKey = ProjectKey(t);
    }

    /// A server read is only a display cache. A later send never writes it back as if the user chose it.
    public async Task ReadChoice(ChatThread t)
    {
        if (shutdown || t.T3ModelPicked || t.T3 is not null || t.SessionProvider != "t3" ||
            t.SessionId is not { } id || !AiModels.IsT3(t.Model)) return;
        var got = await Link.Look("picker:" + id, "t3_thread_configure", new JsonObject { ["threadId"] = id }, life.Token);
        if (shutdown || t.T3ModelPicked || t.SessionId != id || got.Node is not { } node || T3Wire.Setup(node) is not { } setup) return;
        if (setup.Instance.Length > 0 && !t.Busy) t.Model = AiModels.T3(setup.Instance, setup.Model);
        if (AiModels.T3(setup.Instance, setup.Model) == t.Model) t.T3Observed = setup.Options;
    }

    public JsonArray OptionsFor(ChatThread t, string modelId, string? projectKey = null)
    {
        bool same = t.Model == modelId;
        if (!IsDraft(t))
            return same ? T3Wire.Overlay(t.T3?.Options ?? t.T3Observed, t.T3Options) : new JsonArray();
        var project = BloomChatProject(projectKey ?? ProjectKey(t)).Project;
        var options = project is not null && AiModels.T3Parts(modelId) is { } p &&
            project.Instance == p.Instance && project.Model == p.Model ? T3Wire.Options(project.Options) : null;
        return T3Wire.Overlay(options, same ? t.T3?.Options ?? t.T3Options : null);
    }

    /// Bloom-owned threads change on the next send. A thread opened directly from T3 is configured there now.
    public async Task<(T3Agent.Sent Sent, bool NextTurn)> Choose(ChatThread t, string model, JsonArray changes, bool handoff = false)
    {
        if (shutdown || !Settings.Current.T3Link || !Present || t.T3 is null && (!T3Session.On || !AiModels.IsT3(t.Model)))
            return (new(false, "t3-off"), false);
        if (t.T3 is { ViewOnly: true } || T3Threads.AntigravityModel(t.Model)) return (new(false, T3Agent.ViewOnly), false);
        if (PickRefusal(model) is { } refusal) return (new(false, refusal), false);
        if (AiModels.T3Parts(model) is not { } p || Catalog?.Find(p.Instance, p.Model) is not { } entry)
            return (new(false, "no-model"), false);
        foreach (var change in changes.OfType<JsonObject>())
        {
            if (change["id"]?.GetValue<string>() is not { } id || entry.Options.Find(o => o.Id == id) is not { } option ||
                T3Wire.OptionValue(changes, id) is not { } value || !option.Values.Contains(value) ||
                change["value"] is not JsonValue item || item.TryGetValue<bool>(out _) != option.Boolean)
                return (new(false, "bad-effort"), false);
        }
        if (handoff)
        {
            // The handoff card has its own draft. Cancel must leave the chat, settings and T3 untouched.
            if (t.T3 is not { ThreadId: null } draft) return (new(false, "no-model"), false);
            draft.Options = T3Wire.Overlay(t.Model == model ? draft.Options : null, changes);
            draft.Effort = HeldEffort(draft.Options)?.Value;
            t.Model = model;
            t.T3ModelPicked = true;
            return (new(true, "configured"), false);
        }
        if (t.T3 is not null) return await Configure(t, model, null, changes);
        var next = T3Wire.Overlay(t.Model == model ? t.T3Options : null, changes);
        Chats.SetModel(t, model);
        t.T3Options = next.Count == 0 ? null : next;
        if (t.SessionId is not null) SaveOwned?.Invoke(t);
        updated(t);
        return (new(true, "configured"), t.Busy);
    }
}
