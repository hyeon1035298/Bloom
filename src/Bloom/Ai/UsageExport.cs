using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Bloom.Core;

namespace Bloom.Ai;

/// The plan usage as a small file other programs may read (설정 > 홈 화면 > AI 사용량, off by default):
/// `%LOCALAPPDATA%\Bloom\export\ai-usage.json`, the numbers the home shows. It is written when a look has ended (and when
/// something the file shows was changed), never while one runs, and not again when nothing but the time of writing would
/// differ. A reader that watches the folder wakes only for that. The file has percentages used, reset times and the
/// sign-in state; never an e-mail, a token or a folder, and the account's name only as the user wrote it (✎, or T3's
/// name for another PC's account). The 다른 PC 계정 cards (T3OtherPc) come after this PC's accounts, so the taskbar
/// shows them too.
internal static class UsageExport
{
    private const string Rel = @"export\ai-usage.json";
    private static readonly JsonSerializerOptions Compact = new(Json.Options) { WriteIndented = false };
    private static readonly object Gate = new(); // last and queued: the UI thread sets queued, the saver's worker writes it
    private static string? last; // what was written most recently, without the time: an unchanged one isn't written again
    private static Queued? queued; // the newest snapshot not yet written

    // A worker writes the file (no wait for the disk: the next look replaces it anyway); a refused write is tried again
    private static readonly Saver saver = new(Commit, 0);

    public static bool On => Settings.Current.ExportUsage;

    /// The switch: on → the numbers are asked now, and the file follows the look; off → the file goes.
    public static void Set(bool on)
    {
        Settings.Current.ExportUsage = on;
        if (on)
        {
            _ = AiUsage.Refresh(all: false);
            return;
        }
        lock (Gate) queued = null;
        saver.Flush(); // waits for a write under way, so it can't bring the file back after it goes
        lock (Gate) last = null; // after the wait: a write that was under way remembered the file that now goes
        try
        {
            File.Delete(Path.Combine(Paths.Local, Rel));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("usage export off", e);
        }
    }

    /// A look ended (AiUsage.Updated; one that runs says nothing yet), or the order, a name, the interval or what's shown changed.
    public static void Changed()
    {
        if (On && !AiUsage.Busy && !AiUsage.IsMadeUp) Write(true);
    }

    /// Bloom ends: the file says so (`online` false), so a reader doesn't take the last numbers for current ones. Only
    /// when this run wrote it; a file from an earlier run already said so.
    public static void Closed()
    {
        bool wrote;
        lock (Gate) wrote = last is not null || queued is not null;
        if (!On || !wrote || AiUsage.IsMadeUp) return;
        Write(false);
        saver.Flush(); // Bloom is ending: written now, not on a worker
    }

    private static void Write(bool online)
    {
        var snapshot = Make(AiUsage.Accounts, online, 0);
        string body = JsonSerializer.Serialize(snapshot, Compact);
        lock (Gate)
        {
            // compared with the newest snapshot still waiting, else with what was written: a change back to the file's
            // text while another one waits (a refused write) replaces the waiting one instead of leaving it to the next try
            if (body == (queued?.Body ?? last)) return;
            queued = new Queued(body, JsonSerializer.Serialize(snapshot with { WrittenAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds() }, Compact));
        }
        saver.Touch();
    }

    /// On the saver's worker: writes the newest snapshot. It is remembered only once written, so a refused write stays
    /// pending for the saver's next try instead of being skipped as unchanged.
    private static bool Commit()
    {
        Queued? q;
        lock (Gate) q = queued;
        if (q is null) return true;
        if (!Json.TrySaveText(Paths.InLocal(Rel), q.Text, durable: false)) return false;
        lock (Gate)
        {
            last = q.Body;
            if (ReferenceEquals(queued, q)) queued = null;
        }
        return true;
    }

    /// The file's text for these cards (`now`: the time written, UTC seconds).
    public static string Build(List<UsageAccount> cards, bool online, long now) => JsonSerializer.Serialize(Make(cards, online, now), Compact);

    private static Snapshot Make(List<UsageAccount> cards, bool online, long now)
    {
        var s = Settings.Current;
        var accounts = new List<Entry>();
        foreach (var c in cards)
        {
            if (c.Balance is not null) continue; // an API key's card has no limits
            var taken = new HashSet<string>();
            var limits = Ordered(c.Limits).ConvertAll(l => new Cap(l.WindowMins, l.Percent, l.Resets is { } r ? Unix(r) : null, Key(l, taken), l.Title));
            if (c.OtherPc && c.Kind is { } kind)
            {
                // another PC's account has no AiAccount: no alias, taskbar pick or logo of the user's, its company's logo
                // as on its card, and an added account's pace (the taskbar dims a number older than twice that)
                accounts.Add(new Entry(OtherPcId(c.Id), kind, c.Name, c.Plan, null, false, Unix(c.Fetched), AiUsage.ExtraMinutes, limits, null, OfficialLogos.For(kind)));
                continue;
            }
            if (AiAccounts.Find(c.Id) is not { } a) continue;
            int every = a.IsDefault ? (s.UsageMinutes == 5 ? 5 : 10) : AiUsage.ExtraMinutes;
            // the taskbar's pick only while the account still has that limit; the logo the account shows (UsageIcons.Shown)
            string? bar = a.Bar is { } b && limits.Exists(l => l.Key == b) ? b : null;
            string? icon = UsageIcons.Shown(a);
            accounts.Add(new Entry(a.Id, a.Kind, c.Name, c.Plan, UsageAccount.SharedLabel(a.Alias, a.Email ?? c.Who), AiUsage.Failed(a.Id), Unix(c.Fetched), every, limits, bar, icon));
        }
        string? tag = s.UsageTag is "name" or "plan" ? s.UsageTag : null; // none is left out
        return new Snapshot(1, "Bloom", now, online, s.UsageLeft ? "left" : "used", accounts, tag);
    }

    /// An account's limits the taskbar can show, as the file keys them: "session", "week", "session-<model>",
    /// "week-<model>", with names.
    public static List<(string key, string name)> Bars(UsageAccount card)
    {
        var taken = new HashSet<string>();
        var list = new List<(string, string)>();
        foreach (var l in Ordered(card.Limits))
            if (Key(l, taken) is { } key)
                list.Add((key, key == "session" ? Tr("5시간", "5-hour")
                    : l.Model is { } m ? (l.WindowMins == UsageLimit.SessionMins ? Tr($"{m} 5시간", $"{m} 5-hour") : Tr($"{m} 주간", $"{m} Weekly"))
                    : Tr("주간", "Weekly")));
        return list;
    }

    /// The limit an account's taskbar shows (its pick in 설정 > AI 사용량 while the account still has it), else its
    /// week, else its first: the AI chat window's account chip shows the same one.
    public static UsageLimit? BarLimit(UsageAccount card, AiAccount a)
    {
        var taken = new HashSet<string>();
        var keyed = Ordered(card.Limits).Select(l => (l, key: Key(l, taken))).ToList();
        return keyed.Find(x => x.key is not null && x.key == a.Bar).l ?? keyed.Find(x => x.key == "week").l ?? keyed.FirstOrDefault().l;
    }

    // A reader takes the longest window (the later one on a tie) and only the first four limits: the 5-hour session
    // first, then at most two model limits, the all-models week last, so it stays the week a reader finds and the cap never cuts it.
    private static List<UsageLimit> Ordered(List<UsageLimit> limits)
    {
        var models = limits.Where(l => l.Model is not null).Take(2);
        var weeks = limits.Where(l => l.Model is null && l.WindowMins == UsageLimit.WeekMins);
        return limits.Where(l => l.Model is null && l.WindowMins != UsageLimit.WeekMins).Concat(models).Concat(weeks).ToList();
    }

    /// "session", "week", "session-<model>" or "week-<model>" (lower case, anything but letters and digits as -); none for
    /// an odd window. A model with no letters or digits of its own gets "model"; a key already given to another limit of
    /// the account (`taken`, in export order) gets -2, -3 and so on, so no two limits of an account share one.
    private static string? Key(UsageLimit l, HashSet<string> taken)
    {
        string? key = l.Model is { } m
            ? (l.WindowMins == UsageLimit.SessionMins ? "session-" : "week-") + (Regex.Replace(m.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-') is { Length: > 0 } slug ? slug : "model")
            : l.WindowMins switch { UsageLimit.SessionMins => "session", UsageLimit.WeekMins => "week", _ => null };
        if (key is null) return null;
        string unique = key;
        for (int n = 2; !taken.Add(unique); n++) unique = key + "-" + n;
        return unique;
    }

    private static long Unix(DateTime t) => new DateTimeOffset(t).ToUnixTimeSeconds();

    /// An other-PC card's id in the file: "other-" and a hash of its card id. The card id holds T3's instance id, which
    /// can be a sign-in's name; the hash stays the same while the PC and the instance do (the taskbar keys its view by it).
    internal static string OtherPcId(string cardId) =>
        "other-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(cardId)))[..12];

    // The file's shape (v 1); the names follow Json.Options (camelCase, null left out).
    private sealed record Snapshot(int V, string App, long WrittenAt, bool Online, string Show, List<Entry> Accounts, string? Tag);
    private sealed record Entry(string Id, string Kind, string Name, string? Plan, string? Label, bool SignedOut, long FetchedAt, int EveryMins, List<Cap> Limits, string? Bar, string? Icon);
    private sealed record Cap(int? Mins, double Used, long? ResetsAt, string? Key, string Name);

    // A snapshot waiting for the worker: its text without the time (compared with the next one) and the file's text.
    private sealed record Queued(string Body, string Text);
}
