using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bloom.Browser;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.App;

/// The root search: everything that answers a typed line, best first.
internal sealed partial class Engine
{
    // ── root ────────────────────────────────────────────────────────────────────────────────────
    // A broad first letter can match thousands of apps. Keep one cleared buffer for the next line,
    // but not a large-object-heap array. A saved line looked up inside another search gets its own.
    private const int MaxKeptCandidates = 4096;
    private List<RootCandidate>? spareCandidates;

    /// A tool or a hidden launcher no longer needs the last typed line's answer.
    public void LeaveRoot()
    {
        CancelProvider();
        pathLookup.Clear();
    }

    /// What the launcher lists for a typed line. `ordered: false` keeps the default 검색 결과 순서: what runs a saved line
    /// (a chain's step, the AI's run_line) must not change when the user moves a section in 설정. `lookup`: what runs
    /// a saved line looks it up without touching what the launcher shows (its provider's question, its typed path).
    public List<Section> Root(string text, bool ordered = true, bool lookup = false, bool secret = false)
    {
        var sections = new List<Section>();
        // Opening the home has no query, path or provider keyword. Still cancel the old
        // lookups when the user clears the search line, but never for a saved-line lookup.
        if (text.Length == 0)
        {
            if (!lookup) LeaveRoot();
            return RootEmpty(sections);
        }
        var q = new Query(text);
        // an external provider's keyword ("ff 보고서") wins over everything, quicklinks like "g" included: it answers alone
        // (a lookup asks it nothing, so a provider's line has nothing to run)
        if (!q.IsEmpty && lookup && Providers.Match(text) is not null) return sections;
        if (!lookup && RootProvider(text) is { } provided)
        {
            pathLookup.Clear();
            sections.Add(provided);
            return sections;
        }
        // a typed path answers alone: the folder, what is in it, Tab to go in
        if (PathInput.Expand(text) is { } full && full.Contains('\\'))
        {
            sections.Add(RootPath(full, lookup ? stepPaths : pathLookup));
            return sections;
        }
        if (!lookup) pathLookup.Clear();
        if (q.IsEmpty) return RootEmpty(sections);
        if (q.Lower == Expressions.Key) return RootGuide(); // 쓸 수 있는 표현
        // a pasted board share link answers alone: the line holds the share's key, so nothing offers to search the web for it
        if (!lookup && Features.On("board") && RootBoardLink(text) is { } boardLink)
        {
            sections.Add(boardLink);
            return sections;
        }
        // a feature switched off in 설정 > 기능 answers nothing here (Features)
        if (Features.On("board") && RootBoards(text) is { } boards) sections.Add(boards); // "보드 …": making one is what Enter does
        bool noteFirst = false;
        var notes = Features.On("notes") ? RootNotes(text, q, out noteFirst) : null;
        if (notes is not null && noteFirst) sections.Add(notes); // "메모 …": keeping it is what Enter does
        if (Features.On("quicklinks") && TypedQuicklink(text) is { } typed) sections.Add(typed);
        if (Features.On("mine") && TypedCommand(text) is { } mine) sections.Add(mine);
        if (Features.On("winget") && RootWinget(text) is { } install) sections.Add(install);
        if (Features.On("timers") && TimeParse.Read(text) is { } ask)
        {
            var ts = new Section(Tr("타이머와 알림", "Timers and reminders"));
            ts.Items.Add(StartTimerItem(ask, false));
            sections.Add(ts);
        }
        if (Features.On("color") && (TypedColor(text) ?? TypedContrast(text)) is { } color) sections.Add(color);
        if (Features.On("emoji") && RootSymbols(text) is { } symbols) sections.Add(symbols);
        if (Features.On("system") && RootLevel(text) is { } level) sections.Add(level);

        if (Features.On("calc") && Calculator.Evaluate(text) is { } calc)
            sections.Add(new Section(Tr("계산기", "Calculator")) { Items = { CalcItem("calc", calc, lookup, secret) } });
        else if (Features.On("dates") && (DateCalc.Evaluate(text) ?? WorldClock.Evaluate(text)) is { } date)
            sections.Add(new Section(Tr("날짜와 시간", "Date and time")) { Items = { CalcItem(DateId, date, lookup, secret) } });

        var results = new Section(Tr("결과", "Results")) { OrderKey = ResultOrder.Results };
        if (Web.AsUrl(text) is { } url) results.Items.Add(FromUrl(url, text.Trim(), Tr("브라우저에서 열기", "Open in browser"), ItemKind.Url, Tr("링크", "Link")));
        var scored = System.Threading.Interlocked.Exchange(ref spareCandidates, null) ?? [];
        var learned = QueryMemory.Boosts(text); // what was picked for this line before
        int Learned(string id) => learned.TryGetValue(id, out int b) ? b : 0;
        foreach (var a in Apps.Apps)
        {
            int sc = Matcher.Score(q, a.Match);
            if (sc <= 0) continue;
            scored.Add(new(a, sc + Usage.Boost(a.Id) + Learned(a.Id) + 10));
        }
        foreach (var e in SystemItems.All)
        {
            int sc = Matcher.Score(q, e.Match);
            if (sc <= 0 || !Features.Shows(e.Id)) continue;
            scored.Add(new(e, sc + Usage.Boost(e.Id) + Learned(e.Id) + (e.Kind == "cmd" ? 6 : e.Kind == "setting" ? -12 : -6)));
        }
        foreach (var (e, sc) in WindowsSettings.Find(q))
            if (!scored.Exists(c => c.Source is SysEntry own && own.Target == e.Target && own.Args == e.Args && (c.Score >= sc || HasSwitchState(e.Target)))) // not the same page twice
                scored.Add(new(e, sc + Usage.Boost(e.Id) + Learned(e.Id)));
        if (WindowsPrograms.Typed(text, scored.Select(c => c.Source)) is { } program) scored.Add(new(program, Matcher.AtStart + Usage.Boost(program.Id) + Learned(program.Id)));
        foreach (var l in Features.On("quicklinks") ? Quicklinks.Current.Items : new())
        {
            int sc = Matcher.Score(q, l.Match);
            if (sc <= 0) continue;
            string id = "ql:" + l.Id;
            scored.Add(new(l, sc + Usage.Boost(id) + Learned(id) + 4));
        }
        foreach (var c in Features.On("mine") ? UserCommands.Current.Items : new())
        {
            int sc = Matcher.Score(q, c.Match);
            if (sc <= 0) continue;
            string id = "my:" + c.Id;
            scored.Add(new(c, sc + Usage.Boost(id) + Learned(id) + 5));
        }
        foreach (var item in Features.On("system") ? RootToggles(q) : Enumerable.Empty<ResultItem>())
        {
            item.Score += Learned(item.Id) + 2;
            scored.Add(new(item, item.Score));
        }
        foreach (var item in Features.On("layout") ? RootLayouts(q) : Enumerable.Empty<ResultItem>())
        {
            item.Score += Learned(item.Id) + 2;
            scored.Add(new(item, item.Score));
        }
        foreach (var item in ProviderKeywordItems(q)) scored.Add(new(item, item.Score));
        if (Matcher.Score(q, NewGroupMatch) is > 0 and var gs)
        {
            var item = NewGroupItem();
            item.Score = gs + 2;
            scored.Add(new(item, item.Score));
        }
        RootRanking.AppendTop(scored, results.Items, MaterializeRoot);
        if (scored.Capacity <= MaxKeptCandidates)
        {
            scored.Clear();
            spareCandidates = scored;
        }
        if (!lookup) GiveWindows(results.Items); // a saved line opens the app
        if (!lookup && host.Window is { ResultsBeside: true }) LeaveToPreview(results.Items);
        if (results.Items.Count > 0) sections.Add(results);
        if (!lookup && q.Lower is ("계산" or "계산기" or "calc" or "calculator") && Features.On("calc") && CalcHistory.Lines.Count > 0)
        {
            var history = new Section(Tr("기록", "History"))
            {
                Choice = () => Ui.Section2.Link(Tr("기록 지우기", "Clear history"), Tr("기록 지우기", "Clear history"), CalcHistory.Clear),
            };
            foreach (var line in CalcHistory.Lines)
                history.Items.Add(CalcItem("calc:history:" + history.Items.Count, line));
            sections.Add(history);
        }
        int below = sections.Count; // what the line typed out above stays (a quicklink's "yt 고양이"); the lists below lose their hidden rows
        if (notes is not null && !sections.Contains(notes))
        {
            notes.OrderKey = ResultOrder.Notes; // "메모 …" answers the line and stays on top
            sections.Add(notes);
        }
        if (Features.On("windows") && RootWindows(q, lookup) is { } windows) sections.Add(windows);
        if (Features.On("bookmarks") && RootBookmarks(q) is { } marks) sections.Add(marks);
        if (RootRecent(q) is { } recent) sections.Add(recent);
        if (RootSettings(q, sections) is { } settings) sections.Add(settings);
        if (Features.On("color") && RootColorWords(text) is { } colorWords) sections.Add(colorWords); // below the others (ResultOrder.Loose)
        HiddenResults.Strip(sections, below); // the results passed over theirs already (RootRanking)
        ResultOrder.Arrange(sections, ordered ? ResultOrder.Current() : ResultOrder.Default); // 검색 결과 순서, below what answers the typed line
        // anything answered the line: the fallbacks go last; a colour word alone (ResultOrder.Loose) leaves them first
        bool strong = sections.Any(s => s.OrderKey != ResultOrder.Loose);

        var fall = new Section(Tr("다른 곳에서 찾기", "Search elsewhere"), strong ? null : Tr("결과 없음", "No results")) { Fallback = true };
        if (Features.On("chat"))
        {
            var continued = host.TabThread;
            fall.Items.Add(AiItem(text.Trim(), continued));
            if (continued is not null) fall.Items.Add(AiNewItem(text.Trim()));
        }
        fall.Items.Add(WebItem(text.Trim()));
        fall.Items.Add(FindFilesItem(text.Trim()));
        if (strong) sections.Add(fall);
        else sections.Insert(0, fall);
        return sections;
    }

    private ResultItem MaterializeRoot(object source) => source switch
    {
        AppEntry app => FromApp(app),
        SysEntry system => FromSys(system),
        Quicklink link => FromQuicklink(link, null),
        UserCommand command => FromCommand(command, null),
        ResultItem item => item,
        _ => throw new InvalidOperationException("Unknown root search candidate."),
    };

    private const string DateId = "date"; // a date's or a clock's answer among the sums'

    /// An answer on the calculator card (sums, units, dates, other cities' clocks): Enter copies it.
    private static ResultItem CalcItem(string id, CalcAnswer calc, bool lookup = false, bool secret = false) => new()
    {
        Id = id,
        Kind = ItemKind.Calc,
        Title = calc.Value,
        Subtitle = calc.Expr,
        Icon = IconSpec.Of(id == DateId ? G.Calendar : G.Calculator),
        CalcExpr = calc.Expr,
        CalcValue = calc.Value,
        CalcDetail = calc.Detail,
        CalcCaption = calc.Caption,
        PrimaryLabel = calc.Copy.Length > 0 ? Tr("결과 복사", "Copy result") : "",
        PrimaryGlyph = G.Copy,
        // Saved lines (including a chain fed from a private clipboard) are not interactive copies.
        Run = calc.Copy.Length == 0 ? null : lookup ? () => Launch.Copy(calc.Copy, secret) : () => CalcHistory.Copy(calc),
        MoreActions = !lookup && calc.Copy.Length > 0 ? () => new List<ActionItem>
        {
            new() { Title = Tr("서식 포함 복사", "Copy with formatting"), Glyph = G.Copy, Run = () => CalcHistory.Copy(calc, calc.Value) },
            new() { Title = Tr("식과 함께 복사", "Copy with expression"), Glyph = G.Copy, Run = () => CalcHistory.Copy(calc, $"{calc.Expr} = {calc.Value}") },
        } : null,
    };

    private static string Join(params string?[] parts) => string.Join(", ", parts.Where(p => !string.IsNullOrEmpty(p)));

    private static IEnumerable<T> Score<T>(IEnumerable<T> items, Func<T, MatchTarget> target, Query q, Func<T, double>? boost = null)
    {
        var list = new List<(T item, double score)>();
        foreach (var it in items)
        {
            int sc = Matcher.Score(q, target(it));
            if (sc >= Matcher.AsTyped) list.Add((it, sc + (boost?.Invoke(it) ?? 0)));
        }
        list.Sort((a, b) => b.score.CompareTo(a.score));
        return list.Select(x => x.item);
    }

    /// The top files for the root list (Everything), re-ranked by how well the name matches.
    public async Task<Section?> RootFiles(string text, Func<bool> current)
    {
        if (!Settings.Current.FilesInRoot || text.Trim().Length < 2 || PathInput.Looks(text) || Calculator.Evaluate(text) is not null || Providers.Match(text) is not null) return null;
        const uint newest = EverythingClient.SortDateModifiedDesc;
        var words = new FileWords(text);
        var list = await host.Everything.Query(words.Names + NoiseFolders.Without, MostRanked, newest);
        if (list is null || list.Count == 0 || !current()) return null;
        // one named exactly so may be older than all of these
        if (list.Count == MostRanked && words.Itself is { } itself && !list.Exists(words.Is))
            list.InsertRange(0, await host.Everything.Query(itself + NoiseFolders.Without, MostNamed, newest) ?? []);
        return current() ? RankFiles(text, list) : null;
    }

    /// How many of the newest files the root list's are chosen from.
    private const int MostRanked = 60;

    internal Section? RankFiles(string text, List<EvItem> list)
    {
        var q = new Query(text);
        var learned = QueryMemory.Boosts(text);
        bool withExtension = q.Lower.Contains('.');
        var words = q.Lower.Contains(' ') ? Array.ConvertAll(q.Lower.Split(' ', StringSplitOptions.RemoveEmptyEntries), w => new Query(w)) : [];
        var ranked = new List<(EvItem file, int score)>(list.Count);
        int position = 0;
        foreach (var f in list)
        {
            int boost = 0;
            if (HiddenResults.Any || learned.Count > 0)
            {
                string key = (f.IsFolder ? "folder:" : "file:") + f.FullPath.ToLowerInvariant();
                if (HiddenResults.Has(key)) continue;
                boost = learned.GetValueOrDefault(key);
            }
            // A bare word looks for the stem. A typed dot can be part of the extension, and folders have none.
            var name = f.Name.AsSpan();
            if (!withExtension && !f.IsFolder) name = Path.GetFileNameWithoutExtension(name);
            int fit = Matcher.ScoreName(q, name);
            if (fit == 0 && words.Length > 1) fit = InAnyOrder(words, name);
            int score = fit - position++ * 2 + (f.IsFolder ? 4 : 0) + boost;
            if (score > 0 && fit + boost > 0) ranked.Add((f, score));
        }
        if (ranked.Count == 0) return null;
        var s = new Section(Tr("파일", "File"), "Everything") { OrderKey = ResultOrder.Files };
        foreach (var (f, _) in ranked.OrderByDescending(x => x.score).Take(5)) s.Items.Add(FromFile(f, false, text));
        return s;
    }

    /// How well a name fits that has every word of the line, but not as they were typed: as the word that fits it least,
    /// and after a name with that word alone.
    private static int InAnyOrder(Query[] words, ReadOnlySpan<char> name)
    {
        int least = int.MaxValue;
        foreach (var w in words) least = Math.Min(least, Matcher.ScoreName(w, name));
        return Math.Max(0, least - Apart);
    }

    private const int Apart = 60;
}
