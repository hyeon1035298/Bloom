using System.Linq;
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
        if (Settings.Current.T3Pick is { } pick && AiModels.T3Parts(pick) is not null && !T3Threads.AntigravityModel(pick)) return pick;
        if (DefaultModel(BloomChatProject().Project, null, Rows) is { } own) return own;
        return (Catalog?.Providers ?? []).Where(p => p.Enabled && !T3Threads.AntigravityInstance(p.Instance))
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

    /// The projects read once (a Bloom chat's launch needs them before the window has read the list).
    public async Task EnsureProjects()
    {
        if (Projects.Count == 0 && !shutdown) await ReadProjects();
    }

    /// The project a Bloom chat's thread is made in: the one last used for T3 (T3Project), none for 폴더 없이 (a scratch
    /// folder), else T3's first project, else none.
    public (string? ProjectId, T3Project? Project) BloomChatProject()
    {
        string? set = Settings.Current.T3Project;
        if (set == ScratchKey) return (null, null);
        if (set is not null) return (set, Projects.FirstOrDefault(p => p.Id == set));
        return Projects.FirstOrDefault() is { } first ? (first.Id, first) : (null, null);
    }
}
