using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.Ai;

/// The optional home block uses the same read as a cold quick chat. No sidebar search, new thread or saved pick.
internal sealed partial class T3Chats
{
    private static readonly TimeSpan HomeFresh = TimeSpan.FromMinutes(1);
    private DateTime homeAttempt;
    public event Action? HomeChanged;
    public bool HomeLoading { get; private set; }
    public bool HomeUnavailable { get; private set; }

    // Only headers from the default unfiltered read, up to one per project. Never search or read a message for Home.
    private readonly Dictionary<string, T3Row> homeRows = new(StringComparer.Ordinal);

    private void RememberHomeRows(List<T3Row> rows)
    {
        homeRows.Clear();
        foreach (var row in rows)
        {
            if (row.Archived || row.ProjectId is not { Length: > 0 } project) continue;
            if (!homeRows.TryGetValue(project, out var old) || old.Updated < row.Updated) homeRows[project] = row;
        }
        if (!HomeLoading) HomeChanged?.Invoke();
    }

    private void UpdateHomeRow(string id, Func<T3Row, T3Row?> change)
    {
        var row = homeRows.Values.FirstOrDefault(x => x.Id == id);
        if (row?.ProjectId is not { } project) return;
        if (change(row) is { } next) homeRows[project] = next;
        else
        {
            homeRows.Remove(project); // archived: the chat before it comes with the whole list
            if (Query.Length > 0) _ = EnsureProjects(refresh: true); // the sidebar's own read is of the words searched for
        }
        HomeChanged?.Invoke();
    }

    internal T3Row? LastIn(string project) => homeRows.GetValueOrDefault(project);

    internal IOrderedEnumerable<T3Project> ProjectOrder() => Projects.OrderByDescending(p => p.Id == recentProject);

    // An action menu may outlive a list refresh. It must never open the replacement thread or revive an archived one.
    internal T3Row? ResumeRow(T3Row row) => !shutdown && Settings.Current.T3Link && Present && !HomeUnavailable &&
        row.ProjectId is { } project && LastIn(project) is { } current && current.Id == row.Id &&
        Projects.Exists(p => p.Id == project) ? current : null;

    internal ChatThread? Resume(T3Row row, IReadOnlyList<ChatThread> local)
    {
        if (ResumeRow(row) is not { } current) return null;
        // A conversation started in Bloom stays that same conversation, including its draft and its in-flight reply.
        return local.FirstOrDefault(t => t.SessionProvider == "t3" && t.SessionId == row.Id)
            ?? chats.GetValueOrDefault(row.Id) ?? Chat(current);
    }

    // Opening or refreshing Home is the only trigger. A failed read must not turn into a scratch workspace.
    internal async Task LoadHome(bool refresh = false)
    {
        if (shutdown || HomeLoading || !Settings.Current.T3Link || !Present) return;
        var now = DateTime.UtcNow;
        if (!refresh && (now - recentAt < HomeFresh || now - homeAttempt < HomeFresh)) return;
        HomeLoading = true;
        if (refresh) HomeChanged?.Invoke();
        try
        {
            HomeUnavailable = !await EnsureProjects(refresh);
        }
        catch (OperationCanceledException) when (shutdown) { }
        catch (Exception e)
        {
            HomeUnavailable = true;
            Log.Error("T3 projects", e);
        }
        finally
        {
            homeAttempt = DateTime.UtcNow;
            HomeLoading = false;
            if (!shutdown) HomeChanged?.Invoke();
        }
    }

    /// Invoked by a project row. Do not substitute the new default for a project that has disappeared.
    internal ChatThread? HomeDraft(string? project)
    {
        if (shutdown || !Settings.Current.T3Link || !Present || HomeUnavailable ||
            project is not null && Projects.All(p => p.Id != project)) return null;
        var t = Draft();
        t.T3!.ProjectId = project;
        t.T3.Scratch = project is null;
        t.T3ProjectKey = project ?? ScratchKey;
        t.Model = ModelFor(t) ?? AiModels.T3Unset;
        return t;
    }
}
