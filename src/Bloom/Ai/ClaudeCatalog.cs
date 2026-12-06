using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.Ai;

/// The models each Claude account offers, as its own Claude Code lists them (ClaudeModelQuery), kept per account id in
/// claude-models.json so the pickers have them at once on the next start. An account is asked at most once a run, and
/// again once it signs in; the read runs on a worker and Updated follows. Nothing is asked before Start (the app's start,
/// never in demo mode), so until an account's list is in, the pickers offer Claude Code's aliases (Aliases).
internal static class ClaudeCatalog
{
    private const string FileName = "claude-models.json";

    /// The model aliases Claude Code takes for any account, offered until the account's own list is read.
    public static readonly string[] Aliases = { "opus", "fable", "sonnet", "haiku" };

    private static readonly object Gate = new();
    private static Dictionary<string, ClaudeModel[]> lists = new(); // the published snapshot, by account id
    private static readonly HashSet<string> asked = new(); // accounts asked this run
    private static readonly Dictionary<string, long> generations = new(); // Forget moves an account's on: a read under way publishes nothing
    private static bool started;
    private static Task loading = Task.CompletedTask;
    private static Task saving = Task.CompletedTask;

    /// Test hook: replaces the CLI read (exe, home) → models.
    internal static Func<string, string?, Task<ClaudeModel[]?>>? Reader;

    /// Raised (on any thread) when an account's list changed.
    public static event Action? Updated;

    /// Reads the saved lists on a worker. An account's Claude Code is asked only when its list is first wanted this run
    /// (Models), so a run that never shows a Claude model starts no CLI.
    public static void Start()
    {
        if (Demo.On) return;
        lock (Gate)
        {
            if (started) return;
            started = true;
            loading = Task.Run(Load);
        }
    }

    private static void Load()
    {
        var saved = Json.Load<Dictionary<string, ClaudeModel[]>>(Paths.InLocal(FileName));
        lock (Gate)
        {
            var next = new Dictionary<string, ClaudeModel[]>(lists); // this run's reads stand over the file's
            foreach (var (id, models) in saved)
                if (!next.ContainsKey(id) && models?.Where(Valid).ToArray() is { Length: > 0 } usable) next[id] = usable;
            lists = next;
        }
        Updated?.Invoke();
    }

    /// A model from the file with what a hand edit could have left out.
    private static bool Valid(ClaudeModel? m) => m is { Value.Length: > 0, Resolved: not null, DisplayName: not null, Description: not null, Levels: not null };

    /// The account signed in (설정 > AI 계정): its list is read again, whether or not it was this run.
    public static void SignedIn(AiAccount account) => Ask(account, again: true);

    /// The account left: its list goes, and a read under way for it publishes nothing.
    public static void Forget(string accountId)
    {
        lock (Gate)
        {
            generations[accountId] = generations.GetValueOrDefault(accountId) + 1;
            asked.Remove(accountId);
            if (!lists.ContainsKey(accountId)) return;
            lists = lists.Where(e => e.Key != accountId).ToDictionary(e => e.Key, e => e.Value);
            Save();
        }
        Updated?.Invoke();
    }

    /// Asks the account's Claude Code on a worker, once a run unless `again`.
    private static void Ask(AiAccount account, bool again)
    {
        if (Demo.On || account.Kind != "claude") return;
        long generation;
        lock (Gate)
        {
            if (!started || !asked.Add(account.Id) && !again) return;
            generation = generations.GetValueOrDefault(account.Id);
        }
        string id = account.Id;
        string? home = account.Home, custom = Settings.Current.ClaudePath;
        var read = Reader ?? ((exe, h) => ClaudeModelQuery.ReadAsync(exe, OneShot.WorkDir(), h, CancellationToken.None));
        _ = Task.Run(async () =>
        {
            await loading;
            if (ClaudeSession.FindCli(custom) is not { } exe) return;
            var models = await read(exe, home);
            if (models is not { Length: > 0 })
            {
                Log.Write("claude models: none listed for an account");
                return;
            }
            lock (Gate)
            {
                if (generations.GetValueOrDefault(id) != generation) return;
                lists = new Dictionary<string, ClaudeModel[]>(lists) { [id] = models };
                Save();
            }
            Updated?.Invoke();
        });
    }

    /// The lists written after the earlier writes (under Gate).
    private static void Save()
    {
        var now = lists;
        string file = Paths.InLocal(FileName);
        saving = saving.ContinueWith(_ => Json.Save(file, now), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
    }

    /// The writes so far, done (tests wait on it before their data folder goes).
    internal static Task Saving()
    {
        lock (Gate) return saving;
    }

    /// The account's list (the chat account's when none is given); null until it has been read. Asks for it the first
    /// time this run.
    public static ClaudeModel[]? Models(AiAccount? account = null)
    {
        if (Demo.On) return null;
        account ??= AiAccounts.Chat("claude");
        Ask(account, again: false);
        lock (Gate) return lists.TryGetValue(account.Id, out var list) ? list : null;
    }

    /// The listed model `value` runs as: the one of that value, else the one of that family ("fable" →
    /// "claude-fable-5-2[1m]"), else the account's recommended one (a model it no longer offers); null until the list is in.
    public static ClaudeModel? Find(string value, AiAccount? account = null)
    {
        if (Models(account) is not { Length: > 0 } list) return null;
        return list.FirstOrDefault(m => m.Value == value)
            ?? list.FirstOrDefault(m => !m.IsDefault && m.Family.Length > 0 && m.Family == value)
            ?? list.FirstOrDefault(m => m.IsDefault)
            ?? list[0];
    }

    /// The account whose folder `home` is (null: Claude Code's own, the default account).
    public static AiAccount AccountOf(string? home) =>
        AiAccounts.All.Find(a => a.Kind == "claude" && a.Home == home) ?? AiAccounts.Find(AiAccounts.DefaultClaude)!;

    /// What --model gets for `value` on the account in `home`: null to name none, so the CLI runs the account's own
    /// default ("default", or a model the account no longer lists); else the listed value, or `value` itself until the
    /// list is in.
    public static string? CliModel(string value, string? home)
    {
        if (Find(value, AccountOf(home)) is not { } m) return value == ClaudeModel.Default ? null : value;
        return m.IsDefault ? null : m.Value;
    }

    /// Test hook: back to before Start, with no lists and the CLI read itself.
    internal static void Reset()
    {
        lock (Gate)
        {
            started = false;
            asked.Clear();
            generations.Clear();
            lists = new();
            loading = Task.CompletedTask;
            Reader = null;
        }
    }

    /// Test hook: an account's list as if read (null: none).
    internal static void Set(string accountId, ClaudeModel[]? models)
    {
        lock (Gate)
        {
            var next = new Dictionary<string, ClaudeModel[]>(lists);
            if (models is null) next.Remove(accountId);
            else next[accountId] = models;
            lists = next;
        }
    }
}
