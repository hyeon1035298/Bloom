using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// Timers and reminders, and the colour picker's view.
internal sealed partial class Engine
{
    // ── timers ──────────────────────────────────────────────────────────────────────────────────
    /// "10분 타이머 시작" / "1월 1일 (금) 15:00 알림, 회의" for a line the parser understood; a time that is over starts nothing.
    public ResultItem StartTimerItem(TimerAsk ask, bool stay)
    {
        if (ask.Passed)
            return new ResultItem
            {
                Id = "timer:passed",
                Kind = ItemKind.Info,
                Title = Tr("지난 시각입니다", "That time has passed"),
                Subtitle = Tr("다가올 시각을 입력하세요", "Type a time that is still ahead"),
                Accessory = Timers.WhenText(ask.Due),
                Icon = IconSpec.Of(G.Info),
                PrimaryLabel = "",
                Data = ask,
            };
        bool timer = ask.Kind == "timer";
        string title = ask.Repeat is not null ? ask.Label : timer
            ? ask.Label.EndsWith(Tr("타이머", "Timer"), StringComparison.OrdinalIgnoreCase) ? Tr($"{ask.Label} 시작", $"Start {ask.Label}") : Tr($"{Timers.DurationText(ask.Length ?? TimeSpan.Zero)} 타이머 시작, {ask.Label}", $"Start {Timers.DurationText(ask.Length ?? TimeSpan.Zero)} timer, {ask.Label}")
            : ask.Length is { } len ? Tr($"{Timers.DurationText(len)} 뒤 알림, {ask.Label}", $"Remind in {Timers.DurationText(len)}, {ask.Label}") : Tr($"{Timers.WhenText(ask.Due)} 알림, {ask.Label}", $"Remind at {Timers.WhenText(ask.Due)}, {ask.Label}");
        return new ResultItem
        {
            Id = "timer:start",
            Kind = ItemKind.Command,
            Title = title,
            Subtitle = ask.Repeat is { } repeat ? TimerWords.Next(repeat, ask.Due)
                : timer ? Tr($"{Timers.WhenText(ask.Due)} 종료", $"Ends at {Timers.WhenText(ask.Due)}") : ask.Length is null ? ClockAbout(ask.Due) : Tr($"{Timers.WhenText(ask.Due)} 알림", $"Reminder at {Timers.WhenText(ask.Due)}"),
            Icon = IconSpec.Of(timer ? G.Stopwatch : G.Calendar),
            PrimaryLabel = Tr("시작", "Start"),
            StayOpen = stay,
            Data = ask,
            Run = () => StartAsked(ask, stay ? _ => host.Window.Go(Mode.Timers) : null),
        };
    }

    /// Under a reminder at a clock time: how long it is until then. With "오늘" and "내일", which the title says, it names
    /// the day too: after midnight they are easily taken for the ones before.
    private static string ClockAbout(DateTime due)
    {
        string left = Timers.LeftText(due.ToUniversalTime() - DateTime.UtcNow);
        string until = Tr($"{left} 남음", $"{left} left");
        return (due.Date - DateTime.Today).Days is 0 or 1 ? $"{DayTitle(due)}, {until}" : until;
    }

    /// Starts what the line asked for; `then` with when it comes due (the view to show), before the toast.
    private void StartAsked(TimerAsk ask, Action<DateTime>? then)
    {
        var due = ask.StartDue;
        Timers.Add(ask.Kind, ask.Label, due, ask.Repeat);
        then?.Invoke(due);
        host.Window.ShowToast(TimerWords.Started(ask, due));
    }

    private ResultItem TimerItem(TimerEntry e) => FromTimer(e, CancelTimer);

    private void CancelTimer(TimerEntry e) => host.Window.ShowUndo(Tr("취소됨", "Cancelled"), Timers.Remove(e.Id));

    /// `cancel`: how it goes (null: without a word).
    public static ResultItem FromTimer(TimerEntry e, Action<TimerEntry>? cancel = null)
    {
        cancel ??= gone => Timers.Remove(gone.Id);
        bool timer = e.Kind == "timer", paused = e.PausedLeft is not null;
        // A reminder on a later day must not move just because Enter was pressed on it.
        bool extend = !e.Projected && (timer || e.Left < TimeSpan.FromHours(1));
        string more = Tr("5분 더", "+5 min");
        void Extend() => Timers.Extend(e, TimeSpan.FromMinutes(5));
        List<ActionItem> Actions()
        {
            var actions = new List<ActionItem>();
            if (!e.Projected)
            {
                if (!extend) actions.Add(new() { Title = more, Glyph = G.Add, StayOpen = true, Run = Extend });
                if (timer) actions.Add(PauseTimer(e));
                actions.Add(new() { Title = Tr("1분 더", "+1 min"), Glyph = G.Add, StayOpen = true, Run = () => Timers.Extend(e, TimeSpan.FromMinutes(1)) });
            }
            actions.Add(new() { Title = e.Repeat is null ? Tr("취소", "Cancel") : TimerWords.StopRepeat, Keys = "Ctrl+Delete", Glyph = G.Delete, Group = ActionGroup.Away, StayOpen = true, Run = () => cancel(e) });
            return actions;
        }
        return new ResultItem
        {
            Id = e.Projected ? $"timer:{e.Id}:{e.Due}" : "timer:" + e.Id,
            Kind = ItemKind.Command,
            Title = e.Label,
            Subtitle = e.Repeat is not null ? TimerWords.When(e) : paused ? Tr("타이머", "Timer") + Tr(" (멈춤)", " (Paused)")
                : timer ? Tr($"타이머, {Timers.WhenText(e.DueAt)}", $"Timer, {Timers.WhenText(e.DueAt)}") : Tr($"알림, {Timers.WhenText(e.DueAt)}", $"Reminder, {Timers.WhenText(e.DueAt)}"),
            Live = () => Timers.LeftText(e.Left),
            Icon = IconSpec.Of(timer ? G.Stopwatch : G.Calendar),
            PrimaryLabel = extend ? more : "",
            StayOpen = true,
            Run = extend ? Extend : null,
            MoreActions = Actions,
        };
    }

    private static ActionItem PauseTimer(TimerEntry e)
    {
        bool paused = e.PausedLeft is not null;
        return new ActionItem
        {
            Title = paused ? Tr("계속", "Resume") : Tr("일시 정지", "Pause"),
            Glyph = paused ? Music.PlayerGlyph.Play : Music.PlayerGlyph.Pause,
            StayOpen = true,
            Run = () => Timers.SetPaused(e.Id, !paused),
        };
    }

    public List<Section> TimersView(string text) => text.Trim() is { Length: > 0 } typed ? TimersTyped(typed) : TimersBoard();

    /// What the typed line would start, over what waits already.
    private List<Section> TimersTyped(string typed)
    {
        // in this view a bare length, day or time is enough: "10분", "금요일 3시 회의" (as in the 타이머 · 알림 tool)
        var ask = TimeParse.Read(typed, timerField: true);
        bool small = host.Window.StageSmall;
        string title = Tr("새로 시작", "Start New");
        var start = new Section(title) { Place = TimerPlace.Under(title, small, first: true) };
        start.Items.Add(ask is not null ? StartTimerItem(ask, true) : new ResultItem { Id = "timer:help", Kind = ItemKind.Info, Title = Tr("시간을 읽지 못했습니다", "Could not read a time"), Subtitle = Tr("10분, 금요일 3시 회의처럼 입력하세요", "Type something like 10m or friday 3pm meeting"), Icon = IconSpec.Of(G.Info), PrimaryLabel = "" });
        string active = Tr("진행 중", "In progress");
        var waiting = new Section(active) { Place = TimerPlace.Under(active, small, rows: TimerRow.Sheet) };
        foreach (var e in Timers.WithPaused)
        {
            var item = SoonItem(e, twoLines: false);
            item.Data = (Func<ResultItem, Row>)(x => TimerRow.Make(x, small));
            waiting.Items.Add(item);
        }
        if (waiting.Items.Count == 0) return [start];
        return [start, waiting];
    }

    // ── colours ─────────────────────────────────────────────────────────────────────────────────
    /// A colour on the colour view's stage, under `label` (its name, HEX and contrasts are drawn from it there), with
    /// the colour picked right before it to test it against.
    private static Search.Detail ColorDetail(Color c, string label) => new() { Fill = new SolidColorBrush(c), Show = new ColorShow { Label = label, Stops = new[] { c }, Previous = ColorBook.Before(c) } };

    /// The colour view's value cells, in order: a format's name, how it writes a colour in the cell, what its Enter
    /// copies (HEX in the HEX style set in settings) and its Enter's words. A new format (OKLCH) is one more line here;
    /// the cells share the row between them.
    private static readonly (string name, Func<Color, string> write, Func<Color, string> clip, Func<string> copy)[] ValueFormats =
    {
        ("HEX", ColorCss.Hex, ColorCodes.Hex, () => Tr("HEX 복사", "Copy HEX")),
        ("RGB", ColorBook.Rgb, ColorBook.Rgb, () => Tr("RGB 복사", "Copy RGB")),
        ("HSL", ColorBook.Hsl, ColorBook.Hsl, () => Tr("HSL 복사", "Copy HSL")),
    };

    /// A colour's row: Enter copies its HEX; on the colour view's stage under `label` (the recent colours' header by default).
    public ResultItem FromColor(Color c, string id, string? title = null, string? label = null)
    {
        string hex = ColorCss.Hex(c);
        label ??= Tr("최근 색", "Recent Colors");
        return new ResultItem
        {
            Id = id,
            Kind = ItemKind.Command,
            Title = title ?? hex,
            Subtitle = ColorBook.Name(c),
            Icon = IconSpec.Swatch(new SolidColorBrush(c)),
            PrimaryLabel = Tr("HEX 복사", "Copy HEX"),
            PrimaryGlyph = G.Copy,
            Run = () => Search.Launch.Copy(ColorCodes.Hex(c)),
            Detail = () => ColorDetail(c, label),
            MoreActions = () =>
            {
                var list = new List<ActionItem>
                {
                    new() { Title = Tr("RGB 복사", "Copy RGB"), Glyph = G.Copy, Run = () => Search.Launch.Copy(ColorBook.Rgb(c)) },
                    new() { Title = Tr("HSL 복사", "Copy HSL"), Glyph = G.Copy, Run = () => Search.Launch.Copy(ColorBook.Hsl(c)) },
                    ColorFormatActions.Oklch(c),
                    ColorFormatActions.RgbModern(c),
                };
                if (ColorFormatActions.TailwindName(c) is { } tailwind) list.Add(tailwind);
                list.Add(new() { Title = Tr("이 색으로 그라데이션 보기", "View gradients with this color"), Glyph = G.Palette, StayOpen = true, Run = () => host.ShowColor(c) });
                return list;
            },
        };
    }

    /// A gradient's row: a wide bar, its name and what it is, its stops' HEX at the end; Enter copies its CSS. On the
    /// colour view's stage under its name, with `own` (the view's colour, called `ownLabel` there) marked among its stops.
    private ResultItem GradientItem(string id, string name, string about, Color[] stops, Color own, string? ownLabel)
    {
        string css = ColorCodes.Css(stops);
        string hexes = string.Join(" → ", stops.Select(ColorBook.Hex));
        return new ResultItem
        {
            Id = id,
            Kind = ItemKind.Command,
            Title = name,
            Subtitle = about,
            Accessory = hexes,
            Icon = IconSpec.Bar(ColorBook.Brush(stops)),
            PrimaryLabel = Tr("CSS 복사", "Copy CSS"),
            PrimaryGlyph = G.Copy,
            Run = () => Search.Launch.Copy(css),
            Detail = () => new Search.Detail { Fill = ColorBook.Brush(stops), Show = new ColorShow { Label = name, Stops = stops, Own = own, OwnLabel = ownLabel } },
            MoreActions = () =>
            {
                var list = new List<ActionItem> { new() { Title = Tr("색 코드만 복사", "Copy color codes only"), Glyph = G.Copy, Run = () => Search.Launch.Copy(ColorCodes.Codes(stops)) } };
                foreach (var c in stops.Distinct())
                    list.Add(new() { Title = Tr($"{ColorBook.Hex(c)}에서 다시 추천", $"More suggestions from {ColorBook.Hex(c)}"), Glyph = G.Palette, StayOpen = true, Run = () => host.ShowColor(c) });
                return list;
            },
        };
    }

    public List<Section> ColorView(string text)
    {
        var typed = ColorBook.Parse(text) ?? ColorWords.Find(text)?.Color;
        var pickItem = new ResultItem { Id = "color:pick", Kind = ItemKind.Command, Title = Tr("화면에서 색 찍기", "Pick color from screen"), Subtitle = Tr("돋보기로 한 픽셀까지 맞추고 방향키로 미세 이동", "Pixel-accurate magnifier, arrow keys to nudge"), Icon = IconSpec.Of(G.Eyedrop), PrimaryLabel = Tr("찍기", "Pick"), Run = () => host.StartColor() };
        if ((typed ?? ColorBook.Now) is not { } c)
        {
            var empty = new Section(Tr("컬러 피커", "Color Picker"));
            empty.Items.Add(pickItem);
            empty.Items.Add(new ResultItem { Id = "color:help", Kind = ItemKind.Info, Title = Tr("색 코드 입력 가능", "Enter a color code"), Subtitle = "#ff5a8a, rgb(255, 90, 138), hsl(342, 100%, 68%)", Icon = IconSpec.Of(G.Info), PrimaryLabel = "" });
            var none = new List<Section> { empty };
            if (SavedPalettes(null, 4) is { } palettes) none.Add(palettes);
            return none;
        }
        var sections = new List<Section>();
        string label = typed is null ? Tr("찍은 색", "Picked Color") : Tr("입력한 색", "Entered Color");
        // its values as cells in one row under the stage (the header is the stage's), then the fourth cell
        var now = new Section(label, ColorBook.Name(c)) { Cells = true };
        string key = ColorBook.Hex(c);
        foreach (var (name, write, clip, copy) in ValueFormats)
        {
            string value = write(c);
            var cell = FromColor(c, $"color:{name.ToLowerInvariant()}:{key}", value, label);
            cell.Subtitle = name; // the cell's small words over its value
            cell.PrimaryLabel = copy();
            cell.Run = () => Search.Launch.Copy(clip(c));
            now.Items.Add(cell);
        }
        if (typed is not null)
        {
            var keep = FromColor(c, "color:keep:" + key, Tr("최근 색에 추가", "Add to recent colors"), label);
            keep.Icon = IconSpec.Of(G.Add);
            keep.PrimaryLabel = Tr("추가", "Add");
            keep.StayOpen = true;
            keep.Run = () => host.ShowColor(c);
            now.Items.Add(keep);
        }
        else
        {
            pickItem.Detail = () => ColorDetail(c, label); // the stage keeps the colour picked while this cell is chosen
            now.Items.Add(pickItem);
        }
        sections.Add(now);
        sections.AddRange(Suggestions(c, label));

        var recent = new Section(Tr("최근 색", "Recent Colors"));
        foreach (string hex in ColorBook.Current.Recent.Skip(typed is null ? 1 : 0).Take(RecentShown))
            if (ColorBook.Parse(hex) is { } rc)
            {
                var item = FromColor(rc, "recent:" + hex);
                recent.Items.Add(item);
            }
        if (recent.Items.Count > 0) sections.Add(recent);
        if (SavedPalettes(null, 4) is { } kept) sections.Add(kept);
        return sections;
    }

    /// The gradients made from a colour, Bloom's presets near it and the uiGradients near it: the colour view's, and the
    /// palette view's for the swatch picked. `ownLabel`: what the colour view calls `c` ("입력한 색", "찍은 색"), for the
    /// mark on its stop when a gradient is on the stage.
    private List<Section> Suggestions(Color c, string? ownLabel = null)
    {
        string key = ColorBook.Hex(c);
        var grads = new Section(Tr("그라데이션 추천", "Suggested Gradients"));
        int n = 0;
        foreach (var (name, about, stops) in ColorBook.Suggest(c)) grads.Items.Add(GradientItem($"grad:{key}:{n++}", name, about, stops, c, ownLabel));
        var sections = new List<Section> { grads };
        var named = new Section(Tr("어울리는 프리셋", "Matching Presets"));
        foreach (var (name, a, b) in ColorBook.PresetsNear(c, 4)) named.Items.Add(GradientItem("preset:" + name, name, Tr("Bloom 프리셋", "Bloom preset"), new[] { a, b }, c, ownLabel));
        if (named.Items.Count > 0) sections.Add(named);
        var collected = new Section(UiGradients.Name);
        foreach (var (name, stops) in UiGradients.Near(c, UiGradientsShown)) collected.Items.Add(GradientItem("uigradients:" + name, name, UiGradients.Name, stops, c, ownLabel));
        if (collected.Items.Count > 0) sections.Add(collected);
        return sections;
    }

    /// How many of the uiGradients nearest the colour the colour view lists.
    private const int UiGradientsShown = 6;

    /// How many recent colours the colour view lists (and its stage shows as swatches).
    internal const int RecentShown = 8;

    /// A colour typed on the search line: "#ff5a8a" → its swatch, Enter opens the colour view.
    private Section? TypedColor(string text)
    {
        if (ColorBook.Parse(text) is not { } c) return null;
        var item = FromColor(c, "color:typed:" + ColorBook.Hex(c));
        item.Subtitle = $"{ColorBook.Name(c)}, {ColorBook.Rgb(c)}";
        item.PrimaryLabel = Tr("색 보기", "View color");
        item.StayOpen = true;
        item.Run = () => host.ShowColor(c);
        var s = new Section(Tr("색", "Color"));
        s.Items.Add(item);
        return s;
    }
}
