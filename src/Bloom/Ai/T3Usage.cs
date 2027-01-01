using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using Bloom.Core;

namespace Bloom.Ai;

/// 설정 > AI 'T3에서 사용량 받기': the accounts T3 Code runs show the limits T3 reports, and Bloom asks those no more
/// (AiUsage). Bloom reads T3's own provider status cache, `~\.t3\caches\<instance>.json` (one file per provider
/// instance, T3's ServerProvider as it last checked it), and nothing else of `.t3` for it; a file is read again only when
/// its write time changed. Only a Claude or Codex instance with usage limits counts; another file of that folder (an ACP
/// model list, another driver's instance) stands for no account.
///
/// An instance stands for a Bloom account of its kind (a Claude driver for Claude accounts, Codex for ChatGPT ones)
/// signed in with the same e-mail, the one Bloom has seen for that account itself (AiAccount.Email). The cache's e-mail
/// is held in memory for that match only: never saved, logged, exported (UsageExport) or shown; the card keeps Bloom's
/// own. Antigravity, the API balances and the accounts no instance stands for stay Bloom's own looks. An unreadable
/// file, or none: T3 stands for no account. Off with 'T3 Code 연결' too.
///
/// T3 also writes the instances other PCs' T3 reported to it, `caches\linked\<environment>\<instance>.json` (the same
/// shape): they match Bloom's accounts as this PC's do, and the rest become 다른 PC 계정 cards (T3OtherPc). No `linked`
/// folder (a T3 without it): nothing more is read.
internal static class T3Usage
{
    /// T3's id of the Claude window of one model's own week ("seven_day_<model>"): Bloom's model row, file-only.
    private const string ModelWeekPrefix = "seven_day_";

    /// The cache's files that are no provider's status (T3 keeps each ACP agent's model list beside them): not read.
    private const string ModelOptionsPrefix = "acp-model-options-";

    /// How T3 words a plan in an instance's sign-in label ("Claude Max Subscription", "ChatGPT Plus Subscription").
    private const string PlanSuffix = " Subscription";
    private static readonly string[] PlanMakers = { "Claude ", "ChatGPT " };

    /// The folder under the cache where T3 keeps other PCs' instances, one folder per T3 environment.
    private const string LinkedFolder = "linked";

    /// Claude sign-ins whose numbers are no subscription's limits (T3 sends none, so these are only skipped defensively).
    private static readonly string[] NoPlanAuth = { "apiKey", "bedrock" };

    /// T3's Antigravity window ids: Gemini's own ("gemini-5h") and the Claude/GPT group's ("3p-weekly").
    private const string GeminiWindow = "gemini-", ThirdPartyWindow = "3p-";

    /// The folder of T3's provider status cache; a test's stand-in may take its place, so a test never reads the user's.
    internal static Func<string> FolderOf = () => Path.Combine(Paths.Home, ".t3", "caches");

    private static readonly object gate = new();
    private static string? readFolder;
    /// Each file as last read: its write time then (UTC) and the instance it held (null: none Bloom uses).
    private static readonly Dictionary<string, (DateTime Written, T3UsageInstance? Row)> read = new(StringComparer.OrdinalIgnoreCase);

    /// Both switches on: 'T3에서 사용량 받기', and 'T3 Code 연결' (off, nothing of T3's is read).
    public static bool On => Settings.Current.UsageFromT3 && Settings.Current.T3Link;

    /// The cards T3's numbers give, by the id of the account each stands for; none while the switches are off.
    public static Dictionary<string, UsageAccount> Cards(IEnumerable<AiAccount> accounts) =>
        On ? Match(Instances(), accounts) : new Dictionary<string, UsageAccount>();

    /// T3's instances through the switches: none while either is off.
    public static List<T3UsageInstance> Read() => On ? Instances() : new List<T3UsageInstance>();

    /// The instances in T3's cache: a file read before while its write time is the same (a stat, no read), else read now.
    internal static List<T3UsageInstance> Instances()
    {
        // The picker also matches accounts without asking for usage. Neither path reads live accounts in a demo.
        if (Demo.On) return [];
        string folder = FolderOf();
        var now = DateTime.Now;
        var found = Files(folder, null);
        string linked = Path.Combine(folder, LinkedFolder);
        try
        {
            if (Directory.Exists(linked))
                foreach (string environment in Directory.EnumerateDirectories(linked))
                    found.AddRange(Files(environment, Path.GetFileName(environment)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // the other PCs' folders are left for the next look; this PC's own still count
        }
        lock (gate)
        {
            if (folder != readFolder)
            {
                read.Clear();
                readFolder = folder;
            }
            foreach (string gone in read.Keys.Where(k => !found.Exists(f => string.Equals(f.Path, k, StringComparison.OrdinalIgnoreCase))).ToList()) read.Remove(gone);
            foreach (var (path, written, environment) in found)
            {
                if (read.TryGetValue(path, out var had) && had.Written == written) continue;
                try
                {
                    var row = Parse(File.ReadAllText(path), now);
                    read[path] = (written, row is not null && environment is not null ? row with { Linked = environment } : row);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // T3 swaps the file in as Bloom reads it: the next look reads it again (its write time is kept unread)
                }
            }
            return read.Values.Select(v => v.Row).OfType<T3UsageInstance>().ToList();
        }
    }

    /// One folder's provider files with their write times (UTC), `environment` the other PC's for a linked one; none
    /// when the folder is missing or unreadable.
    private static List<(string Path, DateTime Written, string? Environment)> Files(string folder, string? environment)
    {
        try
        {
            return Directory.Exists(folder)
                ? Directory.EnumerateFiles(folder, "*.json").Where(f => !Path.GetFileName(f).StartsWith(ModelOptionsPrefix, StringComparison.OrdinalIgnoreCase)).Select(f => (f, File.GetLastWriteTimeUtc(f), environment)).ToList()
                : new List<(string, DateTime, string?)>();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new List<(string, DateTime, string?)>();
        }
    }

    /// One cache file's instance when it is a Claude, Codex or Antigravity provider's status with usage limits (T3's
    /// ServerProvider: `instanceId`, `driver`, `displayName`, `auth`, `usageLimits`); null for anything else, an instance
    /// T3 has turned off included, a Claude API key or Bedrock sign-in, any instance on an endpoint of its own (a local
    /// model server's numbers are no plan's), and what isn't JSON.
    internal static T3UsageInstance? Parse(string json, DateTime now)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var p = doc.RootElement;
            if (p.ValueKind != JsonValueKind.Object || Str(p, "instanceId") is not { } id || KindOf(Str(p, "driver")) is not { } kind) return null;
            // an instance turned off in T3 is checked no more: its numbers would stand still while Bloom no longer looks
            if (p.TryGetProperty("enabled", out var enabled) && enabled.ValueKind == JsonValueKind.False) return null;
            if (!p.TryGetProperty("usageLimits", out var u) || u.ValueKind != JsonValueKind.Object || Time(Str(u, "checkedAt")) is not { } checkedAt) return null;
            var auth = p.TryGetProperty("auth", out var a) && a.ValueKind == JsonValueKind.Object ? a : default;
            if (auth.ValueKind == JsonValueKind.Object && (auth.TryGetProperty("endpoint", out _)
                || kind == "claude" && Str(auth, "type") is { } type && NoPlanAuth.Contains(type, StringComparer.OrdinalIgnoreCase)))
                return null;
            string? email = auth.ValueKind == JsonValueKind.Object ? Str(auth, "email")?.Trim() : null;
            string? plan = auth.ValueKind == JsonValueKind.Object ? PlanOf(Str(auth, "label")) : null;
            // unavailable as T3's { reason } (or true); a limit T3 may not read yet (needsUsageAccess) is none either
            bool unavailable = u.TryGetProperty("unavailable", out var un) && un.ValueKind is JsonValueKind.True or JsonValueKind.Object
                || u.TryGetProperty("needsUsageAccess", out var na) && na.ValueKind == JsonValueKind.True;
            var windows = u.TryGetProperty("windows", out var w) && w.ValueKind == JsonValueKind.Array ? w.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object).ToList() : new List<JsonElement>();
            var limits = kind switch { "claude" => ClaudeLimits(windows), "gemini" => AntigravityLimits(windows), _ => ChatGptLimits(windows) };
            // a time ahead of now (another clock) is now: the card's age never runs backwards
            return new T3UsageInstance(id, kind, email is { Length: > 0 } ? email : null, plan, checkedAt > now ? now : checkedAt, unavailable, limits) { DisplayName = Str(p, "displayName")?.Trim() };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// The plan in T3's sign-in label: "Claude Max Subscription" → "Max", "ChatGPT Pro 200 Subscription" → "Pro 200";
    /// null for a label of another shape (an API key's).
    internal static string? PlanOf(string? label)
    {
        if (label is null || !label.EndsWith(PlanSuffix, StringComparison.OrdinalIgnoreCase)) return null;
        string plan = label[..^PlanSuffix.Length].Trim();
        foreach (string maker in PlanMakers)
            if (plan.StartsWith(maker, StringComparison.OrdinalIgnoreCase)) plan = plan[maker.Length..].Trim();
        return plan.Length > 0 ? plan : null;
    }

    /// The Bloom account kind of a T3 driver: claude (claudeAgent and the like), chatgpt (codex) or gemini (antigravity,
    /// Bloom's Antigravity card; never matched by e-mail, it has none); null for the rest (the ACP ones have no Bloom
    /// account).
    internal static string? KindOf(string? driver) =>
        driver is null ? null
        : driver.StartsWith("claude", StringComparison.OrdinalIgnoreCase) ? "claude"
        : driver.Equals("codex", StringComparison.OrdinalIgnoreCase) ? "chatgpt"
        : driver.Equals("antigravity", StringComparison.OrdinalIgnoreCase) ? "gemini"
        : null;

    /// Claude's rows as ClaudeUsage gives them: the 5-hour session, the all-models week, then each model's own week
    /// (Model set: only the usage file shows those). T3's other windows (spend, overage) are not rows Bloom shows.
    private static List<UsageLimit> ClaudeLimits(List<JsonElement> windows)
    {
        UsageLimit? session = null, week = null;
        var models = new List<UsageLimit>();
        foreach (var w in windows)
        {
            if (Window(w) is not { } x) continue;
            if (x.Kind == "session") session ??= new UsageLimit(Tr("5시간", "5-hour"), x.Used, x.Resets, x.Mins ?? UsageLimit.SessionMins);
            else if (x.Kind != "weekly") continue;
            else if (!x.Id.StartsWith(ModelWeekPrefix, StringComparison.Ordinal)) week ??= new UsageLimit(Tr("주간", "Weekly"), x.Used, x.Resets, x.Mins ?? UsageLimit.WeekMins);
            else if (ModelOf(x.Id, x.Label) is { } model && !models.Exists(m => m.Model!.Equals(model, StringComparison.OrdinalIgnoreCase)))
                models.Add(new UsageLimit(Tr($"{model} 주간", $"{model} Weekly"), x.Used, x.Resets, x.Mins ?? UsageLimit.WeekMins, model));
        }
        var list = new List<UsageLimit>(2 + models.Count);
        if (session is not null) list.Add(session);
        if (week is not null) list.Add(week);
        list.AddRange(models);
        return list;
    }

    /// A model's week is labelled "Weekly · <model>" by T3; else its id after the prefix.
    private static string? ModelOf(string id, string label)
    {
        int dot = label.LastIndexOf('·');
        string model = dot >= 0 ? label[(dot + 1)..].Trim() : id[ModelWeekPrefix.Length..];
        return model.Length > 0 ? model : null;
    }

    /// ChatGPT's rows as CodexUsage gives them: each window of a known length, named by it. T3's monthly credit limit
    /// (no length) is not a row Bloom shows.
    private static List<UsageLimit> ChatGptLimits(List<JsonElement> windows)
    {
        var list = new List<UsageLimit>(2);
        foreach (var w in windows)
            if (Window(w) is { Kind: "session" or "weekly" or "monthly", Mins: { } mins } x)
                list.Add(new UsageLimit(UsageLimit.Window(mins), x.Used, x.Resets, mins));
        return list;
    }

    /// Antigravity's rows as Bloom's own Antigravity card has them (AntigravityUsage): Gemini's 5-hour and week, then the
    /// Claude/GPT group's. Told apart by T3's window id and kind, not its label.
    private static List<UsageLimit> AntigravityLimits(List<JsonElement> windows)
    {
        UsageLimit? session = null, week = null, otherSession = null, otherWeek = null;
        foreach (var w in windows)
        {
            if (Window(w) is not { } x) continue;
            bool isSession = x.Kind == "session" || x.Id.EndsWith("-5h", StringComparison.OrdinalIgnoreCase);
            bool isWeek = x.Kind == "weekly" || x.Id.EndsWith("-weekly", StringComparison.OrdinalIgnoreCase);
            if (x.Id.StartsWith(GeminiWindow, StringComparison.OrdinalIgnoreCase))
            {
                if (isSession) session ??= AntigravityUsage.Session(x.Used, x.Resets);
                else if (isWeek) week ??= AntigravityUsage.Week(x.Used, x.Resets);
            }
            else if (x.Id.StartsWith(ThirdPartyWindow, StringComparison.OrdinalIgnoreCase))
            {
                if (isSession) otherSession ??= AntigravityUsage.Session(x.Used, x.Resets, AntigravityUsage.ThirdPartyModel);
                else if (isWeek) otherWeek ??= AntigravityUsage.Week(x.Used, x.Resets, AntigravityUsage.ThirdPartyModel);
            }
        }
        return new[] { session, week, otherSession, otherWeek }.OfType<UsageLimit>().ToList();
    }

    /// One window: its id, kind, label, percent used (0-100), reset time (local) and length; null without an id or a
    /// percent.
    private static (string Id, string Kind, string Label, double Used, DateTime? Resets, int? Mins)? Window(JsonElement w)
    {
        if (Str(w, "id") is not { } id || !w.TryGetProperty("usedPercent", out var u) || u.ValueKind != JsonValueKind.Number) return null;
        if (!u.TryGetDouble(out double percent) || !double.IsFinite(percent)) return null;
        double used = Math.Clamp(percent, 0, 100);
        int? mins = w.TryGetProperty("windowDurationMins", out var m) && m.ValueKind == JsonValueKind.Number && m.TryGetDouble(out double d) ? UsageLimit.Mins(d) : null;
        return (id, Str(w, "kind") ?? "other", Str(w, "label") ?? "", used, Time(Str(w, "resetsAt")), mins);
    }

    /// Bloom's cards from T3's instances, by account id: each Claude or ChatGPT account an instance of its kind signed in
    /// with the account's e-mail stands for (this PC's or another PC's alike), with the numbers of the one T3 checked last. An account Bloom knows no e-mail
    /// of, an instance with none, one T3 couldn't read, or one with no rows stands for none (Bloom looks itself rather
    /// than show an empty card). The card keeps Bloom's name and the account's e-mail as Bloom saw it; it is as old as
    /// T3's check.
    internal static Dictionary<string, UsageAccount> Match(IReadOnlyList<T3UsageInstance> instances, IEnumerable<AiAccount> accounts)
    {
        var cards = new Dictionary<string, UsageAccount>();
        foreach (var a in accounts)
        {
            if (a.Kind is not ("claude" or "chatgpt") || a.Email?.Trim() is not { Length: > 0 } email) continue;
            var best = instances.Where(i => i.Kind == a.Kind && i.HasCard && string.Equals(i.Email, email, StringComparison.OrdinalIgnoreCase)).MaxBy(i => i.Checked);
            if (best is null) continue;
            cards[a.Id] = new UsageAccount(a.Kind == "chatgpt" ? "ChatGPT" : "Claude", best.Plan, best.Limits, best.Checked) { Id = a.Id, Who = a.Email };
        }
        return cards;
    }

    private static DateTime? Time(string? iso) =>
        iso is not null && DateTimeOffset.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var t) ? t.LocalDateTime : null;

    private static string? Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;

    /// Tests: every file is read again on the next look.
    internal static void Forget()
    {
        lock (gate)
        {
            readFolder = null;
            read.Clear();
        }
    }
}
