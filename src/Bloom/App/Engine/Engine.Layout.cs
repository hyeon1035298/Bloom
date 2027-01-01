using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Core;
using Bloom.Native;
using Bloom.Search;

namespace Bloom.App;

/// 창 배치: the window in front onto a half, a third, a quarter of its screen, the middle or the next screen. Found by
/// name in the root search ("왼쪽 절반", "left half"), shown as small pictures in their own view under one of the monitors
/// (Launcher.Places.cs), pinnable and given shortcuts like any favorite (Ctrl+K › 단축키 지정).
internal sealed partial class Engine
{
    /// The least a name matches the words typed by to be shown for them.
    private const int LayoutMatch = 560;

    private const string RestoreKey = "restore";
    private const string TopKey = "always-on-top";

    /// The view's groups with their places in reading order, two lines of them each.
    private static readonly (string Title, string[] Keys)[] LayoutGroups =
    [
        (Tr("절반", "Halves"), ["left", "right", "top", "bottom"]),
        (Tr("1/4", "Quarters"), ["top-left", "top-right", "bottom-left", "bottom-right"]),
        (Tr("1/3과 2/3", "Thirds"), ["left-third", "center-third", "right-third", "left-two-thirds", "right-two-thirds"]),
        (Tr("기타", "Other places"), ["maximize", "almost", "center", "next-screen", TopKey]),
    ];

    /// The groups the view has with nothing typed.
    public static int LayoutGroupCount => LayoutGroups.Length;

    /// The monitors and the window to move as LayoutView found them last.
    public LayoutScene? LayoutScene { get; private set; }

    public List<Section> LayoutView(string text)
    {
        var q = new Query(text);
        var target = LayoutTarget();
        LayoutScene = SceneOf(target);
        var sections = new List<Section>();
        foreach (var (title, keys) in LayoutGroups)
        {
            var s = new Section(title) { WindowPlaces = true };
            foreach (string key in keys) Offer(s, key);
            // a button beside the window's picture, and among the places once it is looked for
            if (!q.IsEmpty && keys == LayoutGroups[^1].Keys) Offer(s, RestoreKey);
            if (s.Items.Count > 0) sections.Add(s);
        }
        if (sections.Count > 0) return sections;
        var none = new Section(null);
        none.Empty = new(G.Search, Tr("검색된 배치 없음", "No matching place"), Tr("절반, 1/3, 최대화처럼 검색해 보세요.", "Try half, 1/3 or maximize."));
        return [none];

        void Offer(Section into, string key)
        {
            if (WindowLayout.Find("layout:" + key) is not { } l || (!q.IsEmpty && Matcher.Score(q, l.Match) < LayoutMatch)) return;
            var item = LayoutItem(l, target, tile: true);
            item.MoreActions = () => key == RestoreKey ? [] : [LayoutRestore()];
            into.Items.Add(item);
        }
    }

    /// 원래 크기로, as a step beside any place.
    public ActionItem LayoutRestore()
    {
        var l = WindowLayout.Find("layout:" + RestoreKey)!;
        return new() { Title = l.Name, Glyph = l.Glyph, Run = () => PlaceWindow(l) };
    }

    private static LayoutScene SceneOf(IntPtr target)
    {
        if (Demo.On) return new(LayoutPlan.Sample, Tr("메모장", "Notepad"), null, IconSpec.Shell(System.IO.Path.Combine(Environment.SystemDirectory, "notepad.exe")));
        var plan = WindowLayout.Plan(target);
        if (target == IntPtr.Zero) return new(plan, null, null, null);
        string title = WindowTitle(target);
        // read in the background: until its first list is in, the title stands for the program
        var known = OpenWindows.List().Find(w => w.Handle == target);
        string app = known?.App is { Length: > 0 } name ? name : title;
        return new(plan, app, title.Length > 0 && title != app ? title : null, known?.Exe is { } exe ? IconSpec.Shell(exe) : IconSpec.Of(G.App));
    }

    /// The root search: the layouts whose name matches, scored like commands.
    internal IEnumerable<ResultItem> RootLayouts(Query q)
    {
        IntPtr? target = null;
        foreach (var l in WindowLayout.All)
        {
            int sc = Matcher.Score(q, l.Match);
            if (sc < LayoutMatch) continue;
            var item = LayoutItem(l, target ??= LayoutTarget());
            item.Score = sc + Usage.Boost(l.Id);
            yield return item;
        }
    }

    public ResultItem? LayoutItem(string id) => WindowLayout.Find(id) is { } l ? LayoutItem(l, LayoutTarget()) : null;

    private ResultItem LayoutItem(Layout l, IntPtr target, bool tile = false)
    {
        bool toggle = l.Key == TopKey, on = toggle && WindowLayout.OnTop(target);
        var item = new ResultItem
        {
            Id = l.Id,
            Kind = toggle ? ItemKind.Toggle : ItemKind.Command,
            Title = l.Name,
            Subtitle = target != IntPtr.Zero ? Clip(WindowTitle(target), 48) : toggle ? null : Tr("앞의 창 이동", "Move active window"),
            Accessory = toggle ? TopState(on) : Tr("창 배치", "Window Layout"),
            Icon = l.Glyph != '\0' ? IconSpec.Of(l.Glyph) : IconSpec.Share(l.X, l.Y, l.W, l.H),
            PrimaryLabel = !toggle ? Tr("옮기기", "Move") : on ? Tr("끄기", "Turn off") : Tr("켜기", "Turn On"),
            AsFavorite = new Favorites.Entry { Id = l.Id, Kind = "layout", Title = l.Name },
            StayOpen = toggle,
            Run = () => PlaceWindow(l),
        };
        if (tile) item.Data = (Func<ResultItem, Ui.Row>)(r => Ui.PlaceTile.Make(r, toggle ? on : null));
        return item;
    }

    private static string TopState(bool on) => on ? Tr("켜짐", "On") : Tr("꺼짐", "Off");

    /// A shortcut or a choice in the launcher. A switch stays open to show its new state.
    public void PlaceWindow(Layout l)
    {
        Usage.Touch(l.Id);
        PlaceWindow(l, LayoutTarget());
    }

    private void PlaceWindow(Layout l, IntPtr h)
    {
        var answer = WindowLayout.Apply(l, h);
        OpenWindows.Invalidate();
        if (answer != WindowAnswer.Done)
        {
            string why = answer == WindowAnswer.SingleDisplay ? Tr("연결된 화면 1개", "1 display connected")
                : answer == WindowAnswer.Gone || !OpenWindows.Alive(h) ? Tr("배치할 창 없음", "No window to arrange")
                : Win32.IsHungAppWindow(h) ? Tr("다시 시도하세요", "Please try again") : WindowRefused;
            if (host.Window.IsShowing) host.Window.ShowToast(why);
            else Notices.Result(false, l.Name, why, null);
            return;
        }
        if (l.Key == TopKey && host.Window.IsShowing) host.Window.Refresh(true);
    }

    private ActionItem TopAction(IntPtr h)
    {
        var l = WindowLayout.Find("layout:" + TopKey)!;
        return new() { Title = l.Name, Note = TopState(WindowLayout.OnTop(h)), Glyph = l.Glyph, StayOpen = true, Run = () => PlaceWindow(l, h) };
    }

    private IntPtr LayoutTarget() => Demo.On ? IntPtr.Zero : WindowLayout.Target(host.Clipboard?.LastForeground ?? IntPtr.Zero);

    private static string WindowTitle(IntPtr h)
    {
        int n = Win32.GetWindowTextLength(h);
        if (n <= 0) return "";
        var sb = new System.Text.StringBuilder(n + 1);
        _ = Win32.GetWindowText(h, sb, sb.Capacity);
        return sb.ToString().Trim();
    }

    /// 창 전환's Ctrl+K: the few layouts people reach for most, for that window.
    private IEnumerable<ActionItem> LayoutActions(IntPtr h) =>
        new[] { "layout:left", "layout:right", "layout:maximize", "layout:next-screen" }
            .Select(WindowLayout.Find)
            .OfType<Layout>()
            .Select(l => new ActionItem { Title = Tr(l.Ko, l.En), Glyph = l.Glyph != '\0' ? l.Glyph : G.Layout, Run = () => PlaceWindow(l, h) });
}
