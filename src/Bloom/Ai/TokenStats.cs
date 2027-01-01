using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Threading;
using Bloom.Core;

namespace Bloom.Ai;

/// The token blocks' numbers, counted from the Claude Code and Codex logs of every account (Core\AiAccounts) and of the
/// accounts T3 Code counts (T3Settings.UsageHomes, while 'T3 Code 연결' is on), and from Antigravity's conversations
/// (AntigravityLog), into an index of hourly sums (%LOCALAPPDATA%\Bloom\tokens); no message text is kept. Passes run
/// on a background thread of low priority, only while a block wants them.
///
/// A pass (TokenScan) reads what the logs added since and commits just those changes. The counting thread
/// keeps the summary and catalog offsets (TokenStore); only the sums go to the UI thread. Query sums them without
/// touching the disk. The first count shows how far it got and saves as it goes, so a Bloom closed meanwhile goes on
/// from there.
internal static partial class TokenStats
{
    /// The home blocks that show these numbers (Core\Home.Kinds); a pass runs only while one is on and not folded.
    public static readonly string[] Blocks = ["tokens", "tokenchart", "tokenmodels", "tokensessions"];

    /// A home drawn this soon after a pass ended starts none, unless that pass stopped only because no block wanted
    /// the numbers: it goes on at once. A pass that broke off waits too (no pass after pass on the same fault); a file
    /// that can't be read, or a line too long to keep, does not keep the first count from being over (TokenScan).
    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(2);

    private static Func<TokenPeriod, TokenView>? madeUp;
    private static Dispatcher? ui;
    private static Action<Action>? post; // hands work to the UI thread without waiting (Start; Attach in the tests)
    private static Func<bool> blocks = BlocksWant; // a block wants the numbers
    private static Action spawn = Spawn; // starts the counting thread
    private static IReadOnlyList<TokenBucket> buckets = [];
    private static int version; // the sums or the prices changed: the views made before are old
    private static readonly Dictionary<TokenPeriod, (int Version, long Hour, long LocalHour, int SessionLimit, TokenView View)> views = new();
    private static bool running, again, forget, resume, shown; // resume: the last pass stopped as no block wanted it
    private static int generation; // Reset: whatever an older pass still does is dropped
    private static DateTime? ended; // UTC
    private static int percent = -1;
    private static TokenPrint? lastPrint; // the counting thread's: the listing of the last whole pass that read everything
    private static TokenStore? previous; // closed; no handles or mapped pages survive a pass

    /// On the UI thread: a pass ended having changed the numbers; the first count moved on (at most every 2 s); Reset; SetForQa.
    public static event Action? Updated;

    /// 0…1 while files never read before are being read (the first count, or after Reset): bytes read / bytes to read; null otherwise.
    public static double? Indexing { get; private set; }

    /// When the last pass ended, local time; null before the first.
    public static DateTime? Counted { get; private set; }

    /// The last pass found no Claude Code, Codex or Antigravity log folder.
    public static bool NoLogs { get; private set; }

    private static string IndexPath => Path.Combine(Paths.Local, "tokens", "index.bin");

    /// Host, once, outside QA and the recording mode: the UI dispatcher. Starts no pass; Look does.
    public static void Start(Dispatcher ui)
    {
        TokenStats.ui = ui;
        post = a => ui.BeginInvoke(a);
    }

    /// The home draws a token block: a pass, unless one ended in the last 2 minutes (see Fresh). Nothing before Start,
    /// after SetForQa, while a pass runs, or while no block wants the numbers.
    public static void Look()
    {
        if (post is null || madeUp is not null || running || !Wanted) return;
        if (!resume && ended is { } at && DateTime.UtcNow - at < Fresh) return;
        Run();
    }

    /// ↻: a pass now; asked while one runs, one more follows it.
    public static void Refresh()
    {
        if (post is null || madeUp is not null) return;
        if (running) again = true;
        else Run();
    }

    /// The numbers for a period from what is in memory: no disk, no waiting. The same object until the numbers, the
    /// UTC hour or the local hour change, or a block needs more session rows than the view holds.
    public static TokenView Query(TokenPeriod period, int sessionLimit = int.MaxValue)
    {
        if (madeUp is not null) return madeUp(period);
        var now = DateTime.UtcNow;
        var zone = TimeZoneInfo.Local;
        long hour = now.Ticks / TimeSpan.TicksPerHour, local = TimeZoneInfo.ConvertTimeFromUtc(now, zone).Ticks / TimeSpan.TicksPerHour;
        if (views.TryGetValue(period, out var made) && made.Version == version && made.Hour == hour && made.LocalHour == local
            && made.SessionLimit >= sessionLimit) return made.View;
        var view = TokenQuery.Make(buckets, TokenPrices.Of, period, now, zone, sessionLimit);
        views[period] = (version, hour, local, sessionLimit, view);
        return view;
    }

    /// A key for the same numbers as Query. Asking for more session details doesn't change the charts.
    /// A made-up view or one no longer cached has no such guarantee.
    internal static string? SnapshotKey(TokenView view) =>
        madeUp is null && views.TryGetValue(view.Period, out var made) && ReferenceEquals(made.View, view)
            ? $"{made.Version}:{view.Period}:{made.Hour}:{made.LocalHour}" : null;

    /// 설정's "토큰 집계 지우기": stops a pass, deletes the index, forgets the numbers, counts again from the logs left (if wanted).
    public static void Reset()
    {
        if (post is null || madeUp is not null) return;
        Interlocked.Increment(ref generation);
        forget = true;
        Use([]);
        (Indexing, Counted, ended, resume, percent) = (null, null, null, false, -1);
        Updated?.Invoke();
        if (running) again = true;
        else Run();
    }

    /// QA pictures and the recording mode: made-up views; nothing is read or counted from then on.
    public static void SetForQa(Func<TokenPeriod, TokenView> views, double? indexing = null, bool noLogs = false)
    {
        madeUp = views;
        Indexing = indexing;
        NoLogs = noLogs;
        Counted = DateTime.Now;
        Updated?.Invoke();
    }

    /// The sums the views are made of (the UI thread; also the tests).
    internal static void Use(IReadOnlyList<TokenBucket> sums)
    {
        buckets = sums;
        version++;
        views.Clear();
    }

    /// The tests, in place of Start: `post` hands work to their UI thread, `wanted` stands for the blocks and `start`
    /// for the counting thread (the test calls Next and Publish itself); everything else as at launch. A null `post`
    /// leaves it as before Start.
    internal static void Attach(Action<Action>? post, Func<bool>? wanted = null, Action? start = null)
    {
        Interlocked.Increment(ref generation);
        (ui, TokenStats.post, blocks, spawn, madeUp) = (null, post, wanted ?? BlocksWant, start ?? Spawn, null);
        running = again = forget = resume = shown = false;
        previous = null;
        (Indexing, Counted, ended, percent, NoLogs, lastPrint) = (null, null, null, -1, false, null);
        Use([]);
    }

    /// A block shows the numbers.
    private static bool Wanted => blocks();

    /// A token block is on and not folded.
    private static bool BlocksWant() => Home.Order().Exists(w => w.On && !w.Collapsed && Blocks.Contains(w.Key));

    /// What one pass is to do, fixed on the UI thread: the accounts' log homes, the generation it counts for, whether
    /// the index goes first (Reset), whether any block wants the numbers, whether 설정 > AI 'T3 Code 연결' is on (T3's
    /// homes and Antigravity profiles are counted too: Pass reads them on the counting thread).
    internal sealed record Job(List<(string Kind, string Home)> Homes, int Generation, bool Forget, bool Wanted, bool T3 = false);

    private static void Run()
    {
        running = true;
        again = true;
        spawn();
    }

    private static void Spawn() => new Thread(Passes) { IsBackground = true, Priority = ThreadPriority.Lowest, Name = "token count" }.Start();

    /// The counting thread: passes while the UI thread hands out jobs (one, and one more for each ask during it).
    private static void Passes()
    {
        TokenScan.Background(true);
        try
        {
            while (OnUi(Next) is { } job) Pass(job);
        }
        finally
        {
            TokenScan.Background(false);
        }
    }

    /// On the UI thread: the next job, or null (and no pass runs any more).
    internal static Job? Next()
    {
        bool wanted = madeUp is null && Wanted;
        if (!again || madeUp is not null || (!wanted && !forget))
        {
            running = again = false;
            return null;
        }
        var job = new Job(Homes(), generation, forget, wanted, Settings.Current.T3Link);
        again = forget = false;
        return job;
    }

    /// Each account's folder: its own, or the CLI's default (~\.claude, ~\.codex), hidden ones too (Hidden only takes
    /// the usage card off the home).
    private static List<(string Kind, string Home)> Homes()
    {
        // The counting thread waits on this UI-thread snapshot during a first opening.
        var accounts = AiAccounts.All;
        var homes = new List<(string Kind, string Home)>(accounts.Count);
        foreach (var a in accounts)
            if (a.Kind is "claude" or "chatgpt")
                homes.Add((a.Kind, a.Home ?? (a.Kind == "chatgpt" ? CodexAuth.DefaultHome() : ClaudeWatch.Home)));
        return homes;
    }

    /// One pass. Whatever breaks it off is logged and still sends the end notice (the
    /// blocks no longer show a count going on); one asked for meanwhile still follows.
    private static void Pass(Job job)
    {
        try
        {
            string path = IndexPath;
            if (job.Forget)
            {
                previous = null;
                lastPrint = null;
                TokenScan.ForgetNames();
                TokenStore.Clear(path);
            }
            if (!job.Wanted) return;
            bool prices = TokenPrices.Reload();
            // Bloom's accounts first, then the Claude Code and Codex homes T3 counts (the same folder counted once, by its
            // real path) and Antigravity's folders
            var roots = TokenScan.Roots(job.Homes.Concat(T3Settings.UsageHomes(job.T3)), AntigravityLog.Folders(job.T3));
            // no log written, moved or gone since the last whole pass, and the prices as they were: nothing to read, so the
            // index isn't loaded at all (a pass ends as one that found nothing new)
            if (!job.Forget && !prices && lastPrint is { } last && TokenScan.Look(roots) == last)
            {
                Publish(job, [], null, roots.Count == 0, changed: false, done: true);
                return;
            }
            lastPrint = null;
            using var store = TokenStore.Open(path, previous);
            bool loaded = previous?.Index != store.Index;
            previous = null;
            var index = store.Index;
            index.Now = DateTime.UtcNow;
            bool first = !index.Complete;
            double? left = first ? 0 : null; // the first count's share read
            if (!shown)
            {
                shown = true; // the sums kept, shown before anything is read
                var kept = index.Snapshot();
                Log.Write($"token count: started, {kept.Length} sums and {index.FileCount} files known{(first ? ", first count" : "")}");
                Publish(job, kept, left, null, changed: true, done: false);
            }
            var scan = new TokenScan(index, roots)
            {
                Wanted = () => Current(job) && OnUi(() => madeUp is null && Wanted),
                Progress = p =>
                {
                    left = p;
                    Publish(job, index.Snapshot(), p, null, changed: true, done: false);
                },
                Checkpoint = () =>
                {
                    if (Current(job)) Save(store, path);
                },
            };
            scan.Run();
            if (!Current(job)) return;
            bool saved = !scan.NeedsSave || Save(store, path);
            if (!scan.NeedsSave && scan.Dirty) index.DeferredBytes += scan.BytesRead;
            if (first) Log.Write($"token count: {scan.FilesRead} files, {scan.BytesRead >> 20} MB read, {(index.Complete ? "the first count is done" : "stopped (no block wants it)")}");
            bool changed = scan.Changed || prices || first;
            Publish(job, changed ? index.Snapshot() : [], index.Complete ? null : left, scan.NoLogs, changed, done: true, stopped: scan.Stopped);
            if (saved && index.Complete && !scan.Stopped && !scan.Missed)
            {
                if (store.CanReuse) previous = store;
                lastPrint = scan.Print;
            }
            // An ordinary tail and the new sums don't need a timer watching for a chance to collect.
            if (loaded || first || scan.BytesRead > LogLines.First) MemoryTrim.AfterBigWork("token count");
        }
        catch (Exception e)
        {
            previous = null;
            lastPrint = null;
            TokenScan.ForgetNames();
            if (e is IOException or UnauthorizedAccessException or InvalidDataException) StoreIssue.Report(TokenStore.BasePath(IndexPath));
            Log.Error("token count", e);
            Publish(job, [], null, null, changed: false, done: true, failed: true);
        }
    }

    /// Saves the index; a save that fails (the file held by a scanner, say) is logged and the count goes on: the next
    /// save includes these pending changes too.
    private static bool Save(TokenStore store, string path)
    {
        try
        {
            store.Save();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("token count: index not saved", e);
            TokenScan.ForgetNames();
            StoreIssue.Report(TokenStore.JournalPath(path), writing: true);
            return false;
        }
    }

    /// No Reset came since the job was handed out.
    private static bool Current(Job job) => Volatile.Read(ref generation) == job.Generation;

    /// Hands the sums and the progress to the UI thread, where one of an older generation (a Reset since) or one after
    /// SetForQa is dropped; `done`: the pass ended (`noLogs` as it found; `stopped`: before every file was read, as no
    /// block wanted the numbers; `failed`: it broke off, so the numbers and the note stay as they were). Updated fires
    /// when the numbers changed at the end, at the first end since Bloom started or since Reset, or when the first
    /// count's percent moved.
    internal static void Publish(Job job, TokenBucket[] sums, double? indexing, bool? noLogs, bool changed, bool done, bool stopped = false, bool failed = false)
    {
        post?.Invoke(() =>
        {
            if (job.Generation != generation || madeUp is not null) return;
            if (failed)
            {
                ended = DateTime.UtcNow; // Look waits out Fresh before the next try
                resume = false;
                return;
            }
            bool tell = false;
            if (changed) Use(sums);
            int p = indexing is { } i ? (int)(i * 100) : -1;
            if (p != percent)
            {
                percent = p;
                tell = true;
            }
            Indexing = indexing;
            if (done)
            {
                bool firstEnd = Counted is null; // the blocks said "counting" until now
                ended = DateTime.UtcNow;
                Counted = DateTime.Now;
                resume = stopped;
                tell |= changed || firstEnd || noLogs != NoLogs;
                NoLogs = noLogs ?? NoLogs;
            }
            else tell |= changed && p < 0;
            if (tell) Updated?.Invoke();
        });
    }

    /// Runs `f` on the UI thread and waits for it; default when Bloom is closing.
    private static T? OnUi<T>(Func<T> f)
    {
        try
        {
            return ui is null ? default : ui.Invoke(f);
        }
        catch (Exception e) when (e is OperationCanceledException or InvalidOperationException)
        {
            return default;
        }
    }
}
