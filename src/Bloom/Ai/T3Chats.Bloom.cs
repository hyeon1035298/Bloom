using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.Ai;

/// T3Chats: what a Bloom chat T3 runs (설정 > AI 'AI 채팅에 T3 사용', T3Session) starts with: its model and its project,
/// from what the T3 side has read (the projects, the threads, the catalog) and the picks it keeps (T3Pick, T3Project).
internal sealed partial class T3Chats
{
    /// The model a new Bloom chat on T3 starts on: the one last picked for T3 (never an Antigravity one), else the
    /// project's own or the newest thread's (DefaultModel), else the first model T3's catalog lists on an instance it has
    /// on. Null while none of these is read.
    public string? BloomChatModel()
    {
        if (Settings.Current.T3Pick is { } pick && CanPick(pick)) return pick;
        if (DefaultModel(BloomChatProject().Project, null, Rows) is { } own && CanPick(own)) return own;
        return (Catalog?.Providers ?? []).Where(p => p.Selectable)
            .SelectMany(p => p.Models.Select(m => AiModels.T3(p.Instance, m.Id))).FirstOrDefault();
    }

    /// BloomChatModel once T3's catalog and projects are read (a first send before the window ever read them).
    public async Task<string?> BloomChatModelAsync()
    {
        if (BloomChatModel() is { } known) return known;
        await EnsureProjects();
        await Capabilities();
        return BloomChatModel();
    }

    private string? recentProject;
    private DateTime recentAt;
    private Task<bool>? readingRecent;

    /// The list isn't necessarily in time order (pinned threads). Never take a search result as the default.
    internal static string? RecentProject(IEnumerable<T3Row> rows, List<T3Project> projects) =>
        rows.Where(r => !r.Archived && r.ProjectId is not null && projects.Exists(p => p.Id == r.ProjectId))
            .MaxBy(r => r.Updated)?.ProjectId;

    private void RememberRecent(string? id, List<T3Row> rows)
    {
        recentProject = id;
        recentAt = DateTime.UtcNow;
        HomeUnavailable = false;
        RememberHomeRows(rows);
    }

    /// A cold quick chat may never have opened the sidebar. Read the same defaults without changing its search.
    public Task<bool> EnsureProjects(bool refresh = false)
    {
        if (shutdown) return Task.FromResult(false);
        if (!refresh && DateTime.UtcNow - recentAt < ListStale) return Task.FromResult(true);
        if (readingRecent is not { IsCompleted: false }) readingRecent = ReadRecent();
        return readingRecent;
    }

    private async Task<bool> ReadRecent()
    {
        if (!await ReadProjects()) return false;
        string? project = null;
        List<T3Row> recent = [];
        if (Projects.Count > 0)
        {
            var got = await Link.Look("recent", "t3_thread_list", new JsonObject
            {
                ["allProjects"] = true,
                ["includeSubagents"] = false,
                ["limit"] = ListLimit,
            }, life.Token);
            if (shutdown || got.Node is not JsonObject node || node["threads"] is not JsonArray) return false;
            var (rows, next) = T3Wire.List(node);
            recent = rows;
            project = RecentProject(rows, Projects);
            if (project is null && next is not null) return await FindOlderProject(next.Value);
        }
        RememberRecent(project, recent);
        return true;
    }

    /// A page of scratch threads alone doesn't rule out an older project.
    private async Task<bool> FindOlderProject(int cursor)
    {
        while (!shutdown)
        {
            var got = await Link.Look("older-project", "t3_thread_list", new JsonObject
            {
                ["allProjects"] = true,
                ["includeSubagents"] = false,
                ["limit"] = ListLimit,
                ["cursor"] = cursor,
            }, life.Token);
            if (shutdown || got.Node is not JsonObject node || node["threads"] is not JsonArray) return false;
            var (rows, next) = T3Wire.List(node);
            var project = RecentProject(rows, Projects);
            if (project is not null || next is null || next <= cursor)
            {
                RememberRecent(project, rows);
                return true;
            }
            cursor = next.Value;
        }
        return false;
    }

    /// An explicit destination stays with its own draft. No recent usable project means a scratch folder.
    public (string? ProjectId, T3Project? Project) BloomChatProject(string? picked = null)
    {
        string? set = picked ?? recentProject;
        if (set is null or ScratchKey) return (null, null);
        var project = Projects.FirstOrDefault(p => p.Id == set);
        return (picked ?? project?.Id, project);
    }

    public static bool IsDraft(ChatThread chat) => chat.Messages.Count == 0 && (chat.T3 is { ThreadId: null } ||
        chat.T3 is null && AiModels.IsT3(chat.Model) && chat.SessionId is null);

    /// A previous thread must never be labelled with the project chosen for a different draft.
    public string? ProjectKey(ChatThread chat)
    {
        if (chat.T3 is { } t3) return t3.Scratch ? ScratchKey : t3.ProjectId ?? ScratchKey;
        if (!AiModels.IsT3(chat.Model)) return null;
        if (chat.T3ProjectKey is { } saved) return saved;
        return IsDraft(chat) && recentAt != default ? BloomChatProject().ProjectId ?? ScratchKey : null;
    }

    /// Installed is not connected. Only a reply from T3 confirms the connection.
    public bool? Connected { get; private set; }
    public event System.Action? ConnectionChanged;

    private void Connection(bool? value)
    {
        if (Connected == value || shutdown) return;
        Connected = value;
        ConnectionChanged?.Invoke();
    }

    /// Check before clearing a typed message and attachments. This read cannot post or retry a message.
    public async Task<bool> CheckConnection()
    {
        if (shutdown || !Settings.Current.T3Link || !Present) return false;
        var got = await Link.Look("chat-ready", "t3_project_list", new JsonObject { ["limit"] = 1 }, life.Token);
        if (shutdown || !Settings.Current.T3Link || got.Why == "busy") return false;
        bool connected = got.Node is JsonObject node && node["projects"] is JsonArray;
        Connection(connected);
        return connected;
    }

    public async Task Reconnect()
    {
        if (shutdown || !Settings.Current.T3Link || !Present) return;
        Connection(null);
        await Refresh(projects: true);
        if (shutdown || Connected != true) return;
        foreach (var pair in readers.Where(p => p.Value is null).ToArray()) readers.Remove(pair.Key);
        WatchFeed();
        if (followed is not null && visible) _ = Tick();
    }
}
