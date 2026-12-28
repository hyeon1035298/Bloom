using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.Ai;

internal readonly record struct SessionStart(bool Success, string? Error = null);

/// One conversation's link to a model: Claude Code (a long-lived `claude -p` stream), Codex for ChatGPT (a long-lived
/// `codex app-server`, or one `codex exec` per turn as its fallback), omp (a long-lived `omp --mode rpc`), or an API provider (ApiSession, one HTTP stream per turn). All events are raised on a worker
/// thread.
internal interface IChatSession : IDisposable
{
    string Model { get; }
    string Effort { get; }
    bool FastMode => false; // speed, independent of reasoning; only opt-in CLI sessions override this
    string? SessionId { get; }
    bool Busy { get; }
    bool Alive { get; }
    DateTime LastUsed { get; }

    event Action<string>? SessionStarted;
    event Action<string>? TextDelta;
    event Action<string?>? Status; // "웹 검색 중…", null = clear
    event Action<string>? AssistantText; // a whole message (when no deltas came)
    event Action<bool, string?>? TurnEnded; // ok, error text
    event Action<string>? Exited; // stderr tail
    event Action<ToolAsk>? ToolAsked; // a tool call waits for the user's yes (Claude with Bloom's tools)
    event Action<string>? ToolAskWithdrawn; // the CLI took the question back (request id)

    bool Start(string? resume, out string? error);
    Task<SessionStart> StartAsync(string? resume, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        bool success = Start(resume, out string? error);
        return Task.FromResult(new SessionStart(success, error));
    }
    /// The user's answer to a ToolAsk (Bloom remembers 항상 허용 itself, per action; the CLI is never told to stop asking).
    void Answer(ToolAsk ask, bool allow);
    /// `images`: pictures sent along (Bloom Lens, attached photos) — Claude gets them in the message, Codex through
    /// --image. Other attached files are named in the text; the session may read them and write new ones (Chats.FilesOf).
    bool Send(string text, IReadOnlyList<string> images);
    Task<bool> SendAsync(string text, IReadOnlyList<string> images, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        return Task.FromResult(Send(text, images));
    }
    void Interrupt();
    /// Completes once a disposed session's process is gone (Dispose only starts the ending). A session with no process of
    /// its own is closed at once; the pre-start counts a process still ending against its cap (Chats.PreStart).
    Task Closed => Task.CompletedTask;
}

/// A session that knows how much of the model's memory is in use and can tidy it (omp's get_state and compact). Events
/// are raised on a worker thread.
internal interface IContextGauge
{
    OmpUsage? Usage { get; }
    bool Compacting { get; }

    /// The numbers changed, or a tidy-up started or ended.
    event Action? UsageChanged;

    /// One line about omp's tidying: `running` while it goes on (shown as the status), then the finished line.
    event Action<string, bool>? CompactNote;

    /// The `compact` rpc (`instructions`: what to keep, may be ""); false when it can't start (busy, already tidying, gone).
    bool Compact(string instructions);

    /// Asks omp for the numbers again (the answer raises UsageChanged).
    void RefreshUsage();
}

/// Models and thinking levels as the launcher names them. A model id is a Claude model (a value the account's Claude
/// Code lists, ClaudeCatalog: "default", "opus", "claude-fable-5-2[1m]"; or one of its aliases), a ChatGPT one: "chatgpt:<Codex slug>" ("chatgpt" alone, from older threads,
/// is Codex's own default model), an omp one: "omp:<provider/model>" ("omp:" alone is omp's own default model),
/// an API one: "api:<provider id>:<the provider's model id>", or a T3 Code thread's: "t3:<T3's provider instance>/<model>"
/// (T3Chats; T3 runs it, so it is never in the pickers' lists nor turned through).
internal static class AiModels
{
    /// Claude: "fast" = thinking off (the launcher's quick default, for a model that can turn it off); the rest are
    /// Claude Code's --effort levels. A listed model takes its own (ClaudeLevels); this is every one, for a model not
    /// listed yet.
    public static readonly string[] ClaudeEfforts = { "fast", "low", "medium", "high", "xhigh", "max" };

    private const string ClaudeFast = "fast";

    /// An API model's level that sends none: the model's own default (the only one for a model that has no levels).
    public const string Auto = "auto";

    private const string GptPrefix = "chatgpt:", ApiPrefix = "api:", OmpPrefix = "omp:", T3Prefix = "t3:";

    /// Every level name from lowest to highest, to find the nearest one a model takes.
    private static readonly string[] Rank = { Auto, "fast", "none", "off", "minimal", "low", "medium", "high", "xhigh", "max", "ultra", "persistent" };

    public static bool IsChatGpt(string model) => model == "chatgpt" || model.StartsWith(GptPrefix, StringComparison.Ordinal);

    public static bool IsApi(string model) => model.StartsWith(ApiPrefix, StringComparison.Ordinal);

    public static bool IsOmp(string model) => model.StartsWith(OmpPrefix, StringComparison.Ordinal);

    public static bool IsT3(string model) => model.StartsWith(T3Prefix, StringComparison.Ordinal);

    /// "t3:" + T3's provider instance ("claudeAgent", an account's name) + "/" + its model ("claude-opus-5-5").
    public static string T3(string instance, string model) => T3Prefix + instance + "/" + model;

    /// A T3 model id's provider instance and model; null for the others (or one without both).
    public static (string Instance, string Model)? T3Parts(string model)
    {
        if (!IsT3(model)) return null;
        int slash = model.IndexOf('/', T3Prefix.Length);
        return slash <= T3Prefix.Length || slash == model.Length - 1 ? null : (model[T3Prefix.Length..slash], model[(slash + 1)..]);
    }

    /// The side a model is on: "claude", "chatgpt", "omp" or "api" (Settings.AiProvider's values), or "t3" (never one of
    /// the settings' sides).
    public static string Provider(string model) => IsT3(model) ? "t3" : IsChatGpt(model) ? "chatgpt" : IsApi(model) ? "api" : IsOmp(model) ? "omp" : "claude";

    /// ChatGPT, omp (in a chat) and the APIs have no file tools: attachments go into the message, files come back as ```file: blocks.
    public static bool Inline(string model) => IsChatGpt(model) || IsApi(model) || IsOmp(model);

    public static string Gpt(string slug) => GptPrefix + slug;

    /// "omp:" + "provider/model"; an empty slug is omp's own default model.
    public static string Omp(string slug) => OmpPrefix + slug;

    /// "provider/model" of an omp model id ("" = omp's own default); null for the others.
    public static string? OmpSlug(string model) => IsOmp(model) ? model[OmpPrefix.Length..] : null;

    public static string Api(string provider, string id) => ApiPrefix + provider + ":" + id;

    /// An API model id's provider and the provider's own model id (which may hold ':' itself, as OpenRouter's do).
    public static (string provider, string id)? ApiParts(string model)
    {
        if (!IsApi(model)) return null;
        int colon = model.IndexOf(':', ApiPrefix.Length);
        return colon < 0 ? null : (model[ApiPrefix.Length..colon], model[(colon + 1)..]);
    }

    public static ApiProvider? ApiProviderOf(string model) => ApiParts(model) is { } p ? ApiProviders.Find(p.provider) : null;

    /// An API model that can be used now: its provider has a key and listed it.
    public static bool ApiReady(string model) => ApiParts(model) is { } p && ApiKeys.Has(p.provider) && ApiCatalog.Find(p.provider, p.id) is not null;

    /// Every model for the pickers: Claude's, ChatGPT's, omp's (when omp is on this PC), then each API provider's with a
    /// key, in that order.
    public static List<string> All() => Claude().Concat(GptCatalog.All.Select(m => Gpt(m.Slug))).Concat(OmpModelList.Ids()).Concat(ApiCatalog.Ids()).ToList();

    /// The Claude models the pickers offer: the account's own list (the chat account's when none is given), else Claude
    /// Code's aliases until it is read.
    public static List<string> Claude(AiAccount? account = null) =>
        ClaudeCatalog.Models(account) is { Length: > 0 } list ? list.Select(m => m.Value).ToList() : ClaudeCatalog.Aliases.ToList();

    /// The listed value a Claude model runs as on the chat account ("fable" → "claude-fable-5-2[1m]"; one it no longer
    /// lists → "default"); until the list is in, the model itself when Claude Code can take it, else "default".
    public static string ClaudePick(string model) => ClaudeCatalog.Find(model)?.Value
        ?? (model == ClaudeModel.Default || Array.IndexOf(ClaudeCatalog.Aliases, model) >= 0 || model.StartsWith(ClaudeModel.Prefix, StringComparison.Ordinal) ? model : ClaudeModel.Default);

    /// The Claude model new conversations use: the one set, as the account lists it (ClaudePick).
    public static string ClaudeDefault() => ClaudePick(Settings.Current.AiModel);

    /// The Codex slug of a ChatGPT model id; null = Codex's own default.
    public static string? GptSlug(string model) => model.StartsWith(GptPrefix, StringComparison.Ordinal) ? model[GptPrefix.Length..] : null;

    /// "chatgpt" (older threads) as the model it stands for, so it compares with the menu's ids.
    public static string Normalize(string model) => model == "chatgpt" && GptCatalog.DefaultSlug() is { } s ? Gpt(s) : model;

    // What is known of a Claude or ChatGPT model comes from an account's own list: `account`, the one a conversation runs
    // on (ChatSides.AccountFor), or the one new chats use when none is given. The other sides' models have no account.

    /// A Claude model its account lists with no levels has no effort setting (before the list is in: Haiku), nor an API
    /// or omp model that takes no reasoning level.
    public static bool HasEffort(string model, AiAccount? account = null) => Provider(model) switch
    {
        "t3" => false,
        "chatgpt" => true, // Codex's own levels, never the recommended Claude model's
        "api" or "omp" => Efforts(model).Length > 1,
        _ => ClaudeCatalog.Find(model, account) is { } c ? c.Levels.Length > 0 : model != "haiku",
    };

    /// The levels a model takes: the Claude model's own (ClaudeLevels), the ChatGPT model's own list from Codex, or the API
    /// model's (its provider's rule for it, Auto first; ApiClient sends only these).
    public static string[] Efforts(string model, AiAccount? account = null) => IsT3(model) ? new[] { Auto }
        : IsOmp(model) ? OmpCatalog.LevelsOf(OmpSlug(model)!)
        : IsChatGpt(model) ? GptCatalog.Levels(GptSlug(model), account)
        : IsApi(model) ? ApiParts(model) is { } p && ApiProviders.Find(p.provider) is { } provider ? ApiProviders.EffortsFor(provider, p.id) : new[] { Auto }
        : ClaudeLevels(model, account);

    /// A listed Claude model's levels: "fast" when it can turn thinking off, then its --effort levels ("fast" alone for one
    /// with neither: nothing is sent). Every level until the list is in, so a saved one stands until it can be checked.
    private static string[] ClaudeLevels(string model, AiAccount? account) => ClaudeCatalog.Find(model, account) is not { } c ? ClaudeEfforts
        : c.ThinkingOff ? c.Levels.Prepend(ClaudeFast).ToArray()
        : c.Levels.Length > 0 ? c.Levels : new[] { ClaudeFast };

    /// The same level when the model takes it, else the nearest one below it, else its lowest.
    public static string Fit(string model, string effort, AiAccount? account = null)
    {
        // A cold catalog cannot decide that a saved level is unsupported. Resolve again before sending.
        if (IsChatGpt(model) && effort != ClaudeFast && GptCatalog.Find(GptSlug(model) ?? GptCatalog.DefaultSlug(account), account) is null &&
            Array.IndexOf(Rank, effort) >= 0) return effort;
        var levels = Efforts(model, account);
        if (Array.IndexOf(levels, effort) >= 0) return effort;
        int want = Array.IndexOf(Rank, effort);
        string? best = null;
        int bestRank = -1;
        foreach (string l in levels)
        {
            int r = Array.IndexOf(Rank, l);
            if (r <= want && r > bestRank)
            {
                best = l;
                bestRank = r;
            }
        }
        return best ?? levels[0];
    }

    /// A Bloom chat T3 runs with no model known yet (T3Session): one is picked before its first send (Chats.PrepareT3).
    public const string T3Unset = T3Prefix;

    /// An API side with no model to use: a send names the problem (AiErrors.ApiModelGone) rather than going to Claude.
    public const string ApiUnset = ApiPrefix;

    /// The API model new conversations use, for the settings page and the chats alike: the one set when it can be
    /// used, else a known-good one (ApiCatalog.DefaultModel: the provider's Preferred model it lists, else its first),
    /// else the one set (its list not read yet, or its key gone: the send says so) unless its provider refused it
    /// (ApiCatalog.IsUnusable), else ApiUnset.
    public static string ApiDefault()
    {
        string? set = Settings.Current.ApiModel;
        if (set is not null && ApiReady(set)) return set;
        if (ApiCatalog.DefaultModel() is { } known) return known;
        return set is not null && !(ApiParts(set) is { } p && ApiCatalog.IsUnusable(p.provider, p.id)) ? set : ApiUnset;
    }

    /// New conversations: the model of the side chosen in the settings.
    public static string DefaultModel() => DefaultModel(Settings.Current.AiProvider);

    /// The model new conversations would use on `provider`'s side (claude | chatgpt | omp | api).
    public static string DefaultModel(string provider)
    {
        var s = Settings.Current;
        if (provider == "api") return ApiDefault();
        if (provider == "omp") return Omp(s.OmpChatModel);
        if (provider != "chatgpt") return ClaudeDefault();
        string? slug = s.GptModel is { Length: > 0 } g && (GptCatalog.All.Count == 0 || GptCatalog.Find(g) is not null) ? g : GptCatalog.DefaultSlug();
        return slug is null ? "chatgpt" : Gpt(slug);
    }

    /// The settings' level for that side, fitted to the model.
    public static string DefaultEffort(string model, AiAccount? account = null) => Fit(model, IsOmp(model) ? OmpModelList.EffortOf(OmpSlug(model)!) ?? Settings.Current.OmpChatEffort : IsChatGpt(model) ? Settings.Current.GptEffort : IsApi(model) ? Settings.Current.ApiEffort : Settings.Current.AiEffort, account);

    public static string Name(string m, AiAccount? account = null) => T3Parts(m) is { } t3 ? T3Name(t3.Model)
        : IsT3(m) ? Tr("모델 없음", "No model")
        : IsOmp(m) ? OmpModelList.NameOf(OmpSlug(m)!)
        : IsChatGpt(m) ? GptCatalog.Name(GptSlug(m), account)
        : ApiParts(m) is { } api ? ApiCatalog.Find(api.provider, api.id)?.Name ?? api.id
        : IsApi(m) ? Tr("모델 없음", "No model")
        : ClaudeName(m, account);

    /// A Claude model by the name its account lists it under ("Opus 5.5"; the recommended one marked so); before the list
    /// is in, an alias by its family's name and a full id read as a name.
    private static string ClaudeName(string m, AiAccount? account)
    {
        if (ClaudeCatalog.Find(m, account) is { } c) return c.IsDefault ? c.Name + " " + Tr("(추천)", "(Recommended)") : c.Name;
        if (m == ClaudeModel.Default) return Tr("추천 모델", "Recommended model");
        return m.StartsWith(ClaudeModel.Prefix, StringComparison.Ordinal) ? T3Name(m) : m.Length > 0 ? Cap(m) : "Claude";
    }

    /// "Claude Sonnet" / "ChatGPT GPT-6-Astra" / "omp Sonnet 5.5" / "OpenRouter Kimi K3"; a T3 thread's by its model's
    /// maker: "Claude Opus 5.5", "ChatGPT GPT-6", else "T3 <model>". A name that starts with its maker stands alone.
    public static string Who(string m, AiAccount? account = null)
    {
        string maker = Maker(m), name = Name(m, account);
        return name.StartsWith(maker, StringComparison.OrdinalIgnoreCase) ? name : maker + " " + name;
    }

    /// Whose model it is alone: "Claude", "ChatGPT", "omp", an API's name.
    public static string Maker(string m) => IsT3(m) ? T3Maker(T3Parts(m)?.Model ?? "") : IsOmp(m) ? "omp" : IsChatGpt(m) ? "ChatGPT" : IsApi(m) ? ApiProviderOf(m)?.Name ?? "API" : "Claude";

    /// Who makes a model T3 runs, by its id.
    private static string T3Maker(string model) =>
        model.StartsWith("claude", StringComparison.OrdinalIgnoreCase) ? "Claude"
        : model.StartsWith("gpt", StringComparison.OrdinalIgnoreCase) || model.StartsWith("o", StringComparison.OrdinalIgnoreCase) && model.Length > 1 && char.IsDigit(model[1]) ? "ChatGPT"
        : "T3";

    /// A custom adapter may prefix its model with an account routing key. Strip only that shape for display;
    /// the original id, including the prefix, is what selects the account on the wire.
    internal static string T3DisplayId(string model)
    {
        const string prefix = "custom-";
        int colon = model.IndexOf(':');
        return model.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && colon > prefix.Length && colon < model.Length - 1
            && Guid.TryParseExact(model.AsSpan(prefix.Length, colon - prefix.Length), "D", out _) ? model[(colon + 1)..] : model;
    }

    /// A model id of T3's as people read it: "claude-opus-5-5" → "Opus 5.5", "gpt-6-astra" → "GPT-6 Astra"; one of
    /// another shape stays as it is.
    internal static string T3Name(string model)
    {
        model = T3DisplayId(model);
        var parts = model.Split('-', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return model;
        if (parts[0].Equals("gpt", StringComparison.OrdinalIgnoreCase) && parts.Length > 1)
            return "GPT-" + parts[1] + string.Concat(parts[2..].Select(p => " " + Cap(p)));
        if (!parts[0].Equals("claude", StringComparison.OrdinalIgnoreCase) || parts.Length < 2) return model;
        var words = new List<string> { Cap(parts[1]) };
        var digits = parts[2..].TakeWhile(p => p.Length < 8 && p.All(char.IsDigit)).ToList();
        if (digits.Count > 0) words.Add(string.Join(".", digits));
        words.AddRange(parts[(2 + digits.Count)..].Where(p => !(p.Length == 8 && p.All(char.IsDigit))).Select(Cap)); // a date stamp goes
        return string.Join(" ", words);
    }

    private static string Cap(string w) => w.Length == 0 ? w : char.ToUpperInvariant(w[0]) + w[1..];

    public static string EffortName(string e) => e switch
    {
        Auto => Tr("기본", "Default"),
        ClaudeFast or "none" or "off" => Tr("끔", "Off"),
        "minimal" => Tr("최소", "Minimal"),
        "low" => Tr("낮음", "Low"),
        "medium" => Tr("중간", "Medium"),
        "high" => Tr("높음", "High"),
        "xhigh" => Tr("더 높음", "Extra High"),
        "max" => Tr("최대", "Max"),
        "ultra" => Tr("울트라", "Ultra"),
        _ => Cap(e),
    };

    /// A thinking level as it is said right beside its model: nothing for one that is off or the default, where "Sonnet 끔"
    /// would read as the model being off. `name`: the words it goes by there (EffortName, unless given). Lists and lines
    /// where the level stands under a title of its own name every one.
    public static string? LevelBeside(string? level, Func<string, string>? name = null) =>
        level is null or Auto or ClaudeFast or "none" or "off" ? null : (name ?? EffortName)(level);

    /// "Sonnet, 높음", or the model alone (LevelBeside).
    public static string WithLevel(string model, string? level, Func<string, string>? name = null) =>
        LevelBeside(level, name) is { } said ? model + ", " + said : model;

    public static string Next(string[] list, string cur) => list[(Array.IndexOf(list, cur) + 1) % list.Length];

    /// The sides Ctrl+Shift+M turns through, in order: Claude, ChatGPT, and omp when it is on this PC.
    public static List<string> Sides()
    {
        var list = new List<string> { "claude", "chatgpt" };
        if (OmpCli.FindCli() is not null) list.Add("omp");
        return list;
    }

    /// The model of the side after `current`'s (the one last used there); the settings' side moves with it. A side that
    /// isn't turned through (API) goes to ChatGPT.
    public static string NextSide(string current)
    {
        var sides = Sides();
        Settings.Current.AiProvider = sides[(Math.Max(0, sides.IndexOf(Provider(current))) + 1) % sides.Count];
        return DefaultModel();
    }

    /// The name of the side Ctrl+Shift+M goes to from `current`.
    public static string NextSideName(string current)
    {
        var sides = Sides();
        return sides[(Math.Max(0, sides.IndexOf(Provider(current))) + 1) % sides.Count] switch { "omp" => "omp", "chatgpt" => "ChatGPT", _ => "Claude" };
    }
}
