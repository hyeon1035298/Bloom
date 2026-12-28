using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Bloom.Ai;
using Bloom.Core;

namespace Bloom.Ui;

/// How the token blocks say their numbers, names, periods and tooltips.
internal static partial class TokenViews
{
    private static string NoPrice => Tr("가격 없음", "No price");

    private static string Priced(double? cost) => cost is { } c ? Money(c, true) : NoPrice;

    /// What a block says in place of its numbers; null when the period has some.
    public static string? Nothing(TokenView v, bool noLogs, bool counting) =>
        noLogs ? Tr("Claude Code, Codex, Antigravity 기록이 없습니다", "No Claude Code, Codex, or Antigravity logs")
        : v.Sum.Calls > 0 ? null
        : counting ? Tr("계산 중입니다", "Counting") : Tr("이 기간의 기록이 없습니다", "No logs for this period");

    // ── names ───────────────────────────────────────────────────────────────────────────────────
    /// "Claude Code", "Codex" or "Antigravity" (product names, the same in every language) for a model's provider.
    private static string Source(string provider) => provider switch
    {
        "codex" => "Codex",
        "claude" => "Claude Code",
        AntigravityLog.Provider => "Antigravity",
        _ => provider,
    };

    /// A model's name as people say it: "claude-opus-5-5" → "Opus 5.5", "claude-haiku-4-5" → "Haiku 4.5"; any other
    /// name as the log has it.
    public static string Pretty(string model)
    {
        if (!model.StartsWith("claude-", StringComparison.Ordinal)) return model;
        var parts = model["claude-".Length..].Split('-');
        if (parts.Length < 2 || parts[0].Length == 0 || !parts[0].All(char.IsAsciiLetterLower) || !parts.Skip(1).All(p => p.Length > 0 && p.All(char.IsAsciiDigit))) return model;
        return char.ToUpperInvariant(parts[0][0]) + parts[0][1..] + " " + string.Join(".", parts.Skip(1));
    }

    /// A session's name as its row shows it: a Bloom chat's title (`chat`; none: no kept chat holds that session now,
    /// as one deleted or one that went on in another session), else the title its CLI gave it, else its folder, else
    /// "세션" and the head of its id.
    public static string SessionName(TokenSession s, string? chat) =>
        s.Bloom ? chat ?? Tr("Bloom AI 채팅 (찾을 수 없음)", "Bloom AI Chat (not found)")
        : s.Title ?? s.Folder ?? Tr($"세션 {IdHead(s.Id)}", $"Session {IdHead(s.Id)}");

    private static string IdHead(string id) => id.Length > 8 ? id[..8] : id;

    /// What a session's row says after its name: "Bloom" for a Bloom chat, its folder when the name is its title, else
    /// where it ran (its mark tells that otherwise); then its most-used effort.
    public static string SessionTail(TokenSession s)
    {
        string tail = s.Bloom ? "Bloom" : s.Title is not null && s.Folder is not null ? s.Folder : Source(s.Provider);
        return TopEffort(s.Efforts) is { } e ? tail + ", " + EffortName(e) : tail;
    }

    /// The effort used for the most tokens (the higher of two the same); null when none is known.
    public static TokenEffort? TopEffort(IReadOnlyList<(TokenEffort Effort, long Tokens)> efforts)
    {
        TokenEffort? top = null;
        long most = 0;
        foreach (var (e, tokens) in efforts)
            if (e != TokenEffort.Unknown && tokens > 0 && (tokens > most || tokens == most && e > top))
                (top, most) = (e, tokens);
        return top;
    }

    /// An effort as the logs write it ("xhigh", "max"); "모름" for Unknown.
    public static string EffortName(TokenEffort e) => e == TokenEffort.Unknown ? Tr("모름", "Unknown") : e.ToString().ToLowerInvariant();

    /// The effort mix in the order given (the highest first, unknown last): "max 27% · xhigh 35% · high 38%". `full`:
    /// every effort with its tokens ("max 27% 1.2M"), else those that round to 0% left out. Null when no effort is known.
    public static string? EffortMix(IReadOnlyList<(TokenEffort Effort, long Tokens)> efforts, bool full)
    {
        if (!efforts.Any(x => x.Effort != TokenEffort.Unknown && x.Tokens > 0)) return null;
        double total = efforts.Sum(x => x.Tokens);
        var parts = new List<string>();
        foreach (var (e, tokens) in efforts)
        {
            if (tokens <= 0) continue;
            string share = Percent(tokens / total);
            if (full) parts.Add($"{EffortName(e)} {share} {Count(tokens)}");
            else if (share != "0%") parts.Add($"{EffortName(e)} {share}");
        }
        return string.Join(", ", parts);
    }

    // ── tooltips ────────────────────────────────────────────────────────────────────────────────
    /// A model's: its name and side, its effort mix, its share, its numbers and cost.
    private static string ModelTip(TokenModel m, string name, string source)
    {
        var tip = new List<string> { $"{name}, {source}" };
        if (EffortMix(m.Efforts, true) is { } all) tip.Add("effort " + all);
        tip.Add(ShareLine(m.Share));
        tip.AddRange(Numbers(m.Counts));
        tip.Add(CostLine(m.Cost));
        return string.Join("\n", tip);
    }

    /// A session row's: its name and side; "Bloom" or its folder with the head of its id; its span; its top three models;
    /// its effort mix; its share; its numbers and cost.
    public static string SessionTip(TokenSession s, string name)
    {
        var tip = new List<string>
        {
            $"{name}, {Source(s.Provider)}",
            string.Join(", ", new[] { s.Bloom ? "Bloom" : s.Folder, IdHead(s.Id) }.Where(x => x is not null)),
            Span(s.First, s.Last.AddHours(1)),
        };
        long sum = Math.Max(1, s.Models.Sum(m => m.Tokens));
        tip.Add(string.Join(", ", s.Models.Take(3).Select(m => $"{Pretty(m.Model)} {Percent((double)m.Tokens / sum)}")));
        if (EffortMix(s.Efforts, false) is { } mix) tip.Add("effort " + mix);
        tip.Add(ShareLine(s.Share));
        tip.AddRange(Numbers(s.Counts));
        tip.Add(CostLine(s.Cost));
        if (s.Cost is not null && s.UnpricedTokens > 0)
            tip.Add(Tr($"가격 없는 토큰 {Whole(s.UnpricedTokens)}, 환산액에서 제외", $"{Whole(s.UnpricedTokens)} unpriced tokens, excluded from estimate"));
        return string.Join("\n", tip.Where(t => t.Length > 0));
    }

    private static string CostLine(double? cost) =>
        cost is { } c ? Tr($"환산액 {Money(c, false)}", $"Est. {Money(c, false)}") : Tr("가격 없음, 환산액에서 제외", "No pricing, excluded from estimate");

    /// Its part of the period's tokens.
    private static string ShareLine(double share) => Tr($"토큰 비율 {Percent(share)}", $"Token share {Percent(share)}");

    /// A sum's lines: calls, the kinds of tokens, cache hits.
    private static IEnumerable<string> Numbers(TokenCounts k) =>
        Kinds(k).Prepend(Tr($"호출 {Whole(k.Calls)}", $"{Whole(k.Calls)} calls")).Append(Tr($"캐시 적중 {Percent(k.HitRate)}", $"Cache hit {Percent(k.HitRate)}"));

    /// A sum's tokens by kind.
    private static IEnumerable<string> Kinds(TokenCounts k) =>
    [
        Tr($"입력 {Whole(k.Input)}", $"Input {Whole(k.Input)}"),
        Tr($"출력 {Whole(k.Output)}", $"Output {Whole(k.Output)}"),
        Tr($"캐시 읽기 {Whole(k.CacheRead)}", $"Cache read {Whole(k.CacheRead)}"),
        Tr($"캐시 쓰기 {Whole(k.CacheWrite + k.CacheWriteLong)}", $"Cache write {Whole(k.CacheWrite + k.CacheWriteLong)}"),
    ];

    private static string UnpricedWords(TokenView v)
    {
        string tokens = Count(v.UnpricedTokens);
        // no particle after the number (12.3K은, 2.71B은 read wrong)
        return v.Unpriced == 1 ? Tr($"가격 없는 모델 1개, 환산액에서 빠진 토큰 {tokens}", $"1 unpriced model, {tokens} tokens excluded from estimate")
            : Tr($"가격 없는 모델 {v.Unpriced}개, 환산액에서 빠진 토큰 {tokens}", $"{v.Unpriced} unpriced models, {tokens} tokens excluded from estimate");
    }

    public static string BarTip(TokenBar b, TokenUnit unit)
    {
        string when = unit switch
        {
            TokenUnit.Hour => Hour(b.Start),
            TokenUnit.Week => Tr($"{Day(b.Start)}부터 한 주", $"Week of {Day(b.Start)}"),
            _ => When(b.Start, unit),
        };
        if (b.Counts.Calls == 0) return when + "\n" + Tr("기록 없음", "No logs");
        return string.Join("\n", when,
            Tr($"토큰 {Whole(b.Counts.Total)}", $"{Whole(b.Counts.Total)} tokens"),
            b.Counts.Calls == 1 ? Tr("호출 1", "1 call") : Tr($"호출 {Whole(b.Counts.Calls)}", $"{Whole(b.Counts.Calls)} calls"),
            Tr($"환산액 {Money(b.Cost, false)}", $"Est. {Money(b.Cost, false)}"));
    }

    // ── time ────────────────────────────────────────────────────────────────────────────────────
    private static readonly TokenPeriod[] AllPeriods = [TokenPeriod.Day, TokenPeriod.Week, TokenPeriod.Month, TokenPeriod.Quarter, TokenPeriod.All];

    public static string Short(TokenPeriod p) => p switch
    {
        TokenPeriod.Day => Tr("24시간", "24h"),
        TokenPeriod.Week => Tr("7일", "7d"),
        TokenPeriod.Month => Tr("30일", "30d"),
        TokenPeriod.Quarter => Tr("90일", "90d"),
        _ => Tr("전체", "All"),
    };

    private static string Long(TokenPeriod p) => p switch
    {
        TokenPeriod.Day => Tr("지난 24시간", "Last 24 hours"),
        TokenPeriod.Week => Tr("오늘까지 7일", "Last 7 days"),
        TokenPeriod.Month => Tr("오늘까지 30일", "Last 30 days"),
        TokenPeriod.Quarter => Tr("오늘까지 90일", "Last 90 days"),
        _ => Tr("Bloom이 센 기록 전체", "All logs counted by Bloom"),
    };

    /// Where the span a view covers starts ("11월 23일부터"); null when it has no numbers.
    public static string? Since(TokenView v)
    {
        if (v.Sum.Calls == 0) return null;
        string from = v.Period == TokenPeriod.Day ? Hour(v.From) : Day(v.From);
        return Tr($"{from}부터", $"Since {from}");
    }

    private static string Hour(DateTime t) => t.ToString(Tr("M월 d일 H시", "MMM d, H:00"), Lang.Culture);

    private static string Day(DateTime t) => t.ToString(Tr("M월 d일", "MMM d"), Lang.Culture);

    /// A bar's start as the axis and its tooltip name it: the hour, the day, the week's Monday, the month.
    public static string When(DateTime t, TokenUnit unit) => unit switch
    {
        TokenUnit.Hour => t.ToString(Tr("H시", "H:00"), Lang.Culture),
        TokenUnit.Month => t.ToString(Tr("yyyy년 M월", "MMM yyyy"), Lang.Culture),
        _ => Day(t),
    };

    /// The last bar's time under the chart, which is now in every period.
    public static string LastBar(TokenView v) => v.Unit switch
    {
        TokenUnit.Hour => Tr("지금", "Now"),
        TokenUnit.Day => Tr("오늘", "Today"),
        _ => When(v.Bars[^1].Start, v.Unit),
    };

    /// "11-03 09:00 – 14:00"; across days, each end with its day.
    private static string Span(DateTime from, DateTime to)
    {
        var c = CultureInfo.InvariantCulture;
        string start = from.ToString("MM-dd HH:mm", c);
        return from.Date == to.Date || to == from.Date.AddDays(1) ? $"{start} – {to.ToString("HH:mm", c)}" : $"{start} – {to.ToString("MM-dd HH:mm", c)}";
    }

    // ── numbers ─────────────────────────────────────────────────────────────────────────────────
    /// A count in a few figures: 980, 9,870, 12.3K, 19.7M, 2.71B.
    public static string Count(long n)
    {
        double a = Math.Abs((double)n);
        if (a < 10_000) return Whole(n);
        if (a < 999_500) return Scaled(n / 1e3, "K"); // 999,600 is 1M, not 1000K
        if (a < 999_500_000) return Scaled(n / 1e6, "M");
        return (n / 1e9).ToString(a < 99.995e9 ? "0.##" : "0", CultureInfo.InvariantCulture) + "B";
        static string Scaled(double x, string unit) => x.ToString(Math.Abs(x) < 99.95 ? "0.#" : "0", CultureInfo.InvariantCulture) + unit;
    }

    /// Every figure, with thousands marks: 1,234,567.
    public static string Whole(long n) => n.ToString("N0", CultureInfo.InvariantCulture);

    /// USD: $12.34, $0.03; `compact` past $1,000: $1,235, past $100,000: $123K.
    public static string Money(double usd, bool compact)
    {
        var c = CultureInfo.InvariantCulture;
        if (!compact || usd < 1000) return "$" + usd.ToString("N2", c);
        return usd < 100_000 ? "$" + usd.ToString("N0", c) : "$" + Count((long)Math.Round(usd));
    }

    /// A share as a percent: 94.2%, 0.4%, 100%.
    public static string Percent(double share) => (share * 100).ToString(share >= 0.9995 ? "0" : "0.#", CultureInfo.InvariantCulture) + "%";
}
