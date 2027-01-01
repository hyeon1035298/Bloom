using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Bloom.Core;

namespace Bloom.Ai;

/// The plan usage on the home (AI 사용량), one card per account (Core\AiAccounts): Claude through Claude Code's own
/// `/usage` (ClaudeUsage), ChatGPT through Codex's app-server (CodexUsage) or, if picked, one HTTPS request with the
/// account's Codex sign-in (ChatGptLight). Each CLI runs only while it is asked, with no window, and is closed after
/// it. The default accounts are asked every 5 or 10 minutes (설정 > 홈 화면), added ones every ExtraMinutes; the block's
/// ↻ asks all of them. Claude accounts go one after another, ChatGPT ones beside them.
internal static class AiUsage
{
    /// Added accounts are asked this rarely: each Claude look costs ~470 MB for 4 s, and an account not in use moves little.
    public const int ExtraMinutes = 30;

    private static readonly Dictionary<string, UsageAccount> known = new();
    private static readonly Dictionary<string, DateTime> asked = new();
    private static readonly HashSet<string> failed = new();
    private static List<UsageAccount>? madeUp; // SetForQa: the numbers stay as set
    private static List<T3UsageInstance> linked = new(); // other PCs' instances as of the last pass (T3OtherPc)
    private static DispatcherTimer? timer;
    private static int busy;
    private static int sourceRevision; // an old request stays old even after switching off and back on
    private static bool tried, again, againAll;
    private static bool? available;

    /// A look started or ended, or one account answered (the numbers may have changed).
    public static event Action? Updated;

    public static bool Busy => Volatile.Read(ref busy) == 1;

    /// QA pictures and the recording mode: the numbers are made up (SetForQa).
    public static bool IsMadeUp => madeUp is not null;

    public static DateTime? Fetched { get; private set; }

    /// Claude Code, Codex, or Antigravity CLI is installed, or an API key has a balance card (ApiBalances): the block
    /// shows only then. The CLIs are looked up once, again on each refresh (the lookups scan folders, and the home asks on every draw).
    public static bool Available => (available ??= Find() is not (null, null, null)) || (madeUp is null && ApiBalances.Wanted);

    /// A CLI was installed: whether there is one is looked up again.
    public static void Installed() => available = null;

    /// A sign-in is needed. A missed reading alone changes neither this nor the last card's age.
    public static bool Failed(string id) => failed.Contains(id);

    /// What is known so far, in the accounts' order; a limit whose reset time has passed starts again from 0.
    /// The line under a card's name: the user's own words for the account (홈 편집 ✎), else its e-mail when one kind
    /// has more than one card (`all`: the cards shown); null = none. The card and the limit notices say the same.
    public static string? Who(UsageAccount a, List<UsageAccount> all) =>
        AiAccounts.Find(a.Id)?.Alias is { Length: > 0 } alias ? alias
        : all.Count(o => o.Name == a.Name) > 1 && a.Who is { Length: > 0 } mail ? mail : null;

    /// The user's own words for an account, shown in place of its e-mail (null or empty: the e-mail again).
    public static void Rename(AiAccount a, string? alias)
    {
        a.Alias = alias is { Length: > 0 } ? alias : null;
        Settings.Save();
        UsageExport.Changed();
    }

    /// Filters a card's limits for display and zeroes out any whose reset time has already passed.
    internal static List<UsageLimit> VisibleLimits(UsageAccount a, bool geminiThirdParty, DateTime now)
    {
        var limits = !geminiThirdParty && (a.Id == AiAccounts.DefaultGemini || a.OtherPc && a.Kind == "gemini")
            ? a.Limits.Where(l => l.Model is null).ToList()
            : a.Limits;
        return limits.ConvertAll(l => l.Resets is { } r && r <= now ? l with { Percent = 0, Resets = null } : l);
    }

    public static List<UsageAccount> Accounts
    {
        get
        {
            var now = DateTime.Now;
            bool thirdParty = madeUp is not null || Settings.Current.GeminiThirdPartyUsage;
            // the other PCs' accounts after this PC's, then the API keys' balance cards (the recording mode's made-up
            // cards have neither)
            var own = AiAccounts.All.Where(a => !a.Hidden).Select(a => known.GetValueOrDefault(a.Id)).OfType<UsageAccount>().ToList();
            var source = madeUp ?? own.Concat(OtherPc(own)).Concat(ApiBalances.Cards);
            return source.Select(a => a with { Limits = VisibleLimits(a, thirdParty, now) }).ToList();
        }
    }

    /// The 다른 PC 계정 cards beside this PC's `own` ones; none while T3's switches are off.
    private static List<UsageAccount> OtherPc(List<UsageAccount> own) =>
        T3Usage.On ? T3OtherPc.Cards(linked, AiAccounts.All, own.Exists(c => AiAccounts.Find(c.Id)?.Kind == "gemini")) : new List<UsageAccount>();

    /// The timer (Host, once): the first look a little after start, then every Settings.UsageMinutes. It runs only
    /// while someone needs the numbers (Wanted), checked again at each settings save.
    public static void Start(Dispatcher ui)
    {
        timer = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromSeconds(20) };
        timer.Tick += (_, _) =>
        {
            Schedule();
            if (Wanted) _ = Refresh(all: false);
            else timer.Stop();
        };
        timer.IsEnabled = Wanted;
        Settings.Saved += () => ui.BeginInvoke(Follow);
    }

    /// The home block, the limit notices or the usage file switched on or off: the timer follows (switched on, it counts
    /// a whole interval from now, as the ticks did).
    private static void Follow()
    {
        if (timer is not null && timer.IsEnabled != Wanted) timer.IsEnabled = Wanted;
    }

    /// A look starts (the timer's, the home's first, ↻, a sign-in): the next timed one comes a whole interval after it,
    /// so a look just made is never made again by the timer moments later.
    private static void Restart()
    {
        if (timer is null) return;
        if (!timer.Dispatcher.CheckAccess())
        {
            timer.Dispatcher.BeginInvoke(Restart);
            return;
        }
        timer.Stop();
        Schedule();
        timer.IsEnabled = Wanted;
    }

    /// Someone needs the numbers: the home block, the limit notices (App\Notices) or the usage file (UsageExport).
    private static bool Wanted
    {
        get
        {
            var s = Settings.Current;
            return Home.IsOn("usage") || (s.Notices && (s.NoticeLimit || s.NoticeRecover)) || UsageExport.On;
        }
    }

    /// A change to T3's connection also changes the source of limits. Don't start a poll for a disabled feature.
    public static void SourceChanged()
    {
        Interlocked.Increment(ref sourceRevision);
        if (timer is not null && (Wanted || Busy)) _ = Refresh();
    }

    /// The interval picked in the settings, counted from now.
    public static void Schedule()
    {
        if (timer is not null) timer.Interval = TimeSpan.FromMinutes(Settings.Current.UsageMinutes == 5 ? 5 : 10);
    }

    /// The home shows the block before the first timed look: ask now (QA runs have no timer and never ask).
    public static void FirstLook()
    {
        if (!tried && timer is not null) _ = Refresh();
    }

    /// `all` false (the timer): added accounts only when ExtraMinutes have passed since their last look. Asked while a
    /// look runs (a sign-in just ended, the ChatGPT way changed), one more pass follows it — over every account when
    /// any of those asks wanted all.
    public static async Task Refresh(bool all = true)
    {
        if (madeUp is not null)
        {
            Fetched = DateTime.Now; // the ↻ still answers, with the same numbers
            Updated?.Invoke();
            return;
        }
        if (Interlocked.Exchange(ref busy, 1) == 1)
        {
            again = true;
            againAll |= all;
            return;
        }
        tried = true;
        Updated?.Invoke();
        try
        {
            do
            {
                again = false;
                try
                {
                    await Pass(all);
                }
                catch (Exception e)
                {
                    Log.Error("ai usage", e); // this pass ends; one asked for while it ran still follows
                }
                all = againAll;
                againAll = false;
            }
            while (again);
        }
        finally
        {
            Volatile.Write(ref busy, 0);
            Updated?.Invoke();
        }
    }

    /// One look at the due accounts. The bookkeeping (asked, failed, known) happens on the UI thread only: here before
    /// the asks start and in Done after each; the asks themselves run on pool threads, Claude and ChatGPT side by side.
    private static async Task Pass(bool all)
    {
        Restart();
        // the CLI lookups and T3's cache are disk work (a PATH entry on a lost network share can take seconds): on a pool
        // thread, their results used back here on the UI thread
        int revision = Volatile.Read(ref sourceRevision);
        bool viaT3 = T3Usage.On;
        var ((claudeCli, codexCli, agyCli), instances) = await Task.Run(() => (Find(), T3Usage.Read()));
        if (revision != sourceRevision || viaT3 != T3Usage.On) return; // a new pass is queued; don't put the old source back on the cards
        available = claudeCli is not null || codexCli is not null || agyCli is not null; // installed or removed since the last look
        var now = DateTime.Now;
        var shown = AiAccounts.All.Where(a => !a.Hidden).ToList();
        // the accounts T3 reports (설정 > AI 'T3에서 사용량 받기'): T3's numbers at every pass, no CLI of Bloom's for them
        var fromT3 = T3Usage.Match(instances, shown);
        linked = instances.Where(i => i.Linked is not null).ToList();
        foreach (var a in shown)
            if (fromT3.TryGetValue(a.Id, out var card))
                Done(a, new UsageLookup(card));
        var due = ToAsk(shown, fromT3.Keys.ToHashSet(), all, now, id => asked.GetValueOrDefault(id));
        foreach (var a in due) asked[a.Id] = now;
        Func<AiAccount, Task<UsageLookup>>? claude = claudeCli is null ? null : a => ClaudeUsage.Ask(claudeCli, a);
        bool light = Settings.Current.ChatGptUsage == "light";
        Func<AiAccount, Task<UsageLookup>>? chatgpt = !light && codexCli is null ? null : a => AskChatGpt(a, codexCli, light, revision);
        Func<AiAccount, Task<UsageLookup>>? gemini = agyCli is null ? null : a => AntigravityUsage.Ask(agyCli, a);
        var c = Task.Run(() => Each(due.Where(a => a.Kind == "claude").ToList(), claude, revision));
        var g = Task.Run(() => Each(due.Where(a => a.Kind == "chatgpt").ToList(), chatgpt, revision));
        var m = Task.Run(() => Each(due.Where(a => a.Kind == "gemini").ToList(), gemini, revision));
        var b = Task.Run(() => Balances()); // the API keys' balances beside them: one HTTPS request each, no CLI
        bool any = await c | await g | await m | await b;
        if (revision == sourceRevision && (any || fromT3.Count > 0 || linked.Count > 0)) Fetched = DateTime.Now;
    }

    /// The accounts a pass asks: none T3 reports (`fromT3`); the default ones every pass, the added ones when `all` or
    /// when ExtraMinutes have passed since `lastAsked`.
    internal static List<AiAccount> ToAsk(IEnumerable<AiAccount> shown, IReadOnlySet<string> fromT3, bool all, DateTime now, Func<string, DateTime> lastAsked) =>
        shown.Where(a => !fromT3.Contains(a.Id) && (all || a.IsDefault || now - lastAsked(a.Id) >= TimeSpan.FromMinutes(ExtraMinutes))).ToList();

    /// The API balance cards asked again; one provider's failure keeps its old card and the others'.
    private static async Task<bool> Balances()
    {
        try
        {
            return await ApiBalances.RefreshAsync().ConfigureAwait(false);
        }
        catch (Exception e)
        {
            Log.Error("api balances", e);
            return false;
        }
    }

    /// An API key was added, replaced or removed: only the balance cards are asked again (no CLI runs for that).
    public static async Task RefreshBalances()
    {
        if (madeUp is not null) return;
        if (await Task.Run(() => Balances())) Fetched = DateTime.Now;
        Updated?.Invoke();
    }

    /// If picked, the light way first; when it gives nothing (a token Bloom may not refresh ran out, the endpoint changed) Codex's
    /// own app-server, which refreshes its sign-in itself — not while tokens the light way refreshed still wait to be
    /// saved (CodexAuth.Unsaved), since Codex would send the spent refresh token.
    private static async Task<UsageLookup> AskChatGpt(AiAccount a, string? codexCli, bool light, int revision)
    {
        var answer = light ? await ChatGptLight.Ask(a) : default;
        return answer.Card is not null || revision != Volatile.Read(ref sourceRevision) || codexCli is null || CodexAuth.Unsaved(a.Home)
            ? answer : await CodexUsage.Ask(codexCli, a);
    }

    /// One account after another (a second CLI never runs beside the first); true when any answered. No CLI for the
    /// kind (`ask` null): nothing is asked and no account is called signed out.
    private static async Task<bool> Each(List<AiAccount> accounts, Func<AiAccount, Task<UsageLookup>>? ask, int revision)
    {
        if (ask is null) return false;
        bool any = false;
        foreach (var a in accounts)
        {
            // a sign-in still waiting for its file runs in the folder: no CLI starts there on the old sign-in, and the
            // account is not called signed out (AiUsage.SignedIn asks it once the file is written, its terminal open or not)
            if (revision != Volatile.Read(ref sourceRevision)) return false;
            if (UsageLogin.SigningIn(a)) continue;
            UsageLookup r = default;
            if (AiAccounts.SignedIn(a))
            {
                try
                {
                    r = await ask(a);
                }
                catch (Exception e)
                {
                    Log.Error("ai usage " + a.Kind, e); // one account's failure leaves the others asked
                }
            }
            else r = UsageLookup.NeedsLogin;
            // A new sign-in or removal drops the entry in asked. The previous sign-in's answer cannot put it back.
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                if (revision == sourceRevision && asked.ContainsKey(a.Id)) Done(a, r);
            });
            any |= r.Card is not null;
        }
        return any;
    }

    /// An account's answer, on the UI thread: its card, or its sign-in marked as needed.
    internal static void Done(AiAccount a, UsageLookup answer)
    {
        if (answer.Card is not { } r)
        {
            if (answer.SignedOut && failed.Add(a.Id)) Updated?.Invoke();
            return;
        }
        failed.Remove(a.Id);
        // a look that could not read the plan or the e-mail (the account file being written meanwhile) keeps the last ones
        if (known.TryGetValue(a.Id, out var last) && (r.Who is null || string.Equals(r.Who, last.Who, StringComparison.OrdinalIgnoreCase)))
            r = r with { Plan = r.Plan ?? last.Plan, Who = r.Who ?? last.Who };
        known[a.Id] = r with { Id = a.Id };
        if (r.Who is { Length: > 0 } who && who != a.Email)
        {
            a.Email = who;
            Settings.Save();
        }
        Updated?.Invoke();
    }

    /// A sign-in just finished: the account is due at once (its last failed look no longer counts); the other added ones
    /// wait for their own time.
    public static void SignedIn(string id)
    {
        // The same folder can now belong to another sign-in. Match T3 only after this CLI identifies it.
        if (AiAccounts.Find(id) is { IsDefault: false, Email: not null } account)
        {
            account.Email = null;
            Settings.Save();
        }
        known.Remove(id);
        asked.Remove(id);
        failed.Remove(id);
        _ = Refresh(all: false);
    }

    /// An account left the list: its card goes too.
    public static void Forget(string id)
    {
        known.Remove(id);
        asked.Remove(id);
        failed.Remove(id);
        Updated?.Invoke();
    }

    /// QA pictures and the recording mode: made-up numbers instead of the PC's own (none: a PC without an AI); nothing is
    /// asked from then on.
    public static void SetForQa(params UsageAccount[] accounts)
    {
        madeUp = accounts.Select((a, i) => a.Id.Length > 0 ? a : a with { Id = "qa" + i }).ToList();
        available = accounts.Length > 0;
        tried = true;
        Fetched = DateTime.Now;
    }

    /// A QA picture of a signed-out card: the account counts as failed (SetForQa's accounts only).
    public static void FailForQa(string id) => failed.Add(id);

    private static (string? claude, string? codex, string? agy) Find() => (
        ClaudeSession.FindCli(Settings.Current.ClaudePath),
        CodexSession.FindCli(Settings.Current.CodexPath),
        AntigravityUsage.FindCli(Settings.Current.AgyPath));
}
