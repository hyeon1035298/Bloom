using System.Collections.Generic;
using System.Linq;
using Bloom.Addons;

namespace Bloom.Ui;

/// Where on 설정 > 애드온 each of the add-on's settings is changed. Every key the add-on has belongs to exactly one
/// line (the tests check it against the add-on's key list); the "More" sections are folded under 자세히 at first.
internal static class TaskbarMap
{
    internal enum Section { Folders, FoldersMore, Look, LookMore, SizeMore, Tray, TrayMore, Island, IslandMore }

    internal enum Control
    {
        Switch, // its own switch row (from the schema's name)
        Choice, // segmented choice, or a list with many options
        Number, // a slider, or a number field for a wide range
        Text,
        Shown, // a chip that shows a tray icon: on = the hide* key false
        Chip, // a chip that is the key itself
        Bell, // the bell's chip (shown / hidden) and its "only when new" switch under 자세히
        Curated, // a row written for the page (size, background, start button, media, usage, island, hover)
        SetWith, // set together with a curated row, never shown alone (size.enabled, autohide.enabled)
        Running, // the running folder's switch and name in the folder editor
        Kept, // records the add-on keeps for itself (the island's place on each monitor): no line of their own
    }

    internal readonly record struct Entry(string Key, Section Section, Control Control);

    public static readonly Entry[] Entries =
    {
        // 모양
        new(TaskbarMode.Key, Section.Look, Control.Choice),
        new("taskbar.thisMonitor", Section.Look, Control.Switch),
        new("taskbar.placeWindows", Section.Look, Control.Switch),
        new("size.enabled", Section.Look, Control.SetWith),
        new("pill.theme", Section.Look, Control.SetWith), // Bloom's own light or dark (AddonHub.FollowTheme)
        new("pill.glass", Section.Look, Control.SetWith), // Bloom's own 유리 효과 (AddonHub.FollowTheme)
        new(AddonHub.StyleKey, Section.Look, Control.SetWith), // Bloom's own 스타일 (AddonHub.FollowTheme)
        new("start.mode", Section.Look, Control.Curated),
        new("pill.edge", Section.Look, Control.Curated), // 작업표시줄 위치's monitor map (SettingsView.EdgeMap)
        new("pill.monitorEdges", Section.Look, Control.Curated), // the same map, a monitor's own edge when the add-on can set it
        new("pill.align", Section.Look, Control.Choice),
        new("pill.cornerRadius", Section.LookMore, Control.Number),
        new("pill.blur", Section.LookMore, Control.Number),
        new("pill.tintOpacity", Section.LookMore, Control.Number),
        new("pill.enabled", Section.LookMore, Control.Switch),
        new("search.hidden", Section.LookMore, Control.Switch),
        // 크기와 간격
        new("size.taskbarHeight", Section.SizeMore, Control.Number),
        new("size.iconSize", Section.SizeMore, Control.Number),
        new("size.iconSpacing", Section.SizeMore, Control.Number),
        new("usage.gapBefore", Section.SizeMore, Control.Number),
        new("usage.gapAfter", Section.SizeMore, Control.Number),
        // 트레이
        new("tray.hideVolume", Section.Tray, Control.Shown),
        new("tray.hideNetwork", Section.Tray, Control.Shown),
        new("tray.hideBattery", Section.Tray, Control.Shown),
        new("tray.hideMicrophone", Section.Tray, Control.Shown),
        new("tray.hideCopilot", Section.Tray, Control.Shown),
        new("tray.bell", Section.Tray, Control.Bell),
        new("tray.clock", Section.Tray, Control.Choice),
        new("tray.clockFormat", Section.Tray, Control.Choice),
        new("media.enabled", Section.Tray, Control.Curated),
        new("usage.enabled", Section.Tray, Control.Curated),
        new("tray.hideLocation", Section.TrayMore, Control.Shown),
        new("tray.hideStudioEffects", Section.TrayMore, Control.Shown),
        new("tray.hideRecall", Section.TrayMore, Control.Shown),
        new("tray.hideLanguageBar", Section.TrayMore, Control.Shown),
        new("tray.hideLanguageExtras", Section.TrayMore, Control.Shown),
        new("media.maxWidth", Section.TrayMore, Control.Number),
        new("calls.discord", Section.TrayMore, Control.Switch),
        new("usage.logoColor", Section.Tray, Control.Curated), // 아이콘 색, one setting with the home cards' (Settings.UsageLogo)
        new("usage.shape", Section.Tray, Control.Curated),
        new("usage.sessions", Section.Tray, Control.Curated),
        new("usage.chat", Section.Tray, Control.Curated),
        new("tray.panelsNearTray", Section.TrayMore, Control.Switch),
        new("tray.centerStill", Section.TrayMore, Control.Switch),
        // 숨김 아일랜드
        new("island.enabled", Section.Island, Control.Curated),
        new("autohide.enabled", Section.Island, Control.SetWith),
        new("island.reveal", Section.Island, Control.Choice),
        new("island.color", Section.Island, Control.Choice),
        new("island.showClock", Section.Island, Control.Chip),
        new("island.showMedia", Section.Island, Control.Chip),
        new("island.showUsage", Section.Island, Control.Chip),
        new("island.showMemory", Section.Island, Control.Chip),
        new("island.showCpu", Section.Island, Control.Chip),
        new("island.hoverTransparency", Section.Island, Control.Curated),
        new("island.positions", Section.IslandMore, Control.Kept), // set by Ctrl-dragging the island
        new("island.font", Section.IslandMore, Control.Curated), // 글꼴, a list of the installed fonts (SettingsView.IslandFont)
        new("island.textSize", Section.IslandMore, Control.Number),
        new("island.transparency", Section.IslandMore, Control.Number),
        new("island.height", Section.IslandMore, Control.Number),
        new("island.width", Section.IslandMore, Control.Number),
        new("island.clockAt", Section.IslandMore, Control.Choice),
        new("island.mediaAt", Section.IslandMore, Control.Choice),
        new("island.usageAt", Section.IslandMore, Control.Choice),
        new("island.memoryAt", Section.IslandMore, Control.Choice),
        new("island.cpuAt", Section.IslandMore, Control.Choice),
        new("autohide.revealZone", Section.IslandMore, Control.Number),
        new("autohide.showDelay", Section.IslandMore, Control.Number),
        new("autohide.hideDelay", Section.IslandMore, Control.Number),
        new("autohide.animation", Section.IslandMore, Control.Number),
        new("island.morph", Section.IslandMore, Control.Switch), // the island's own motion
        new("autohide.slide", Section.IslandMore, Control.Switch), // the taskbar's own slide
        new("autohide.keepHiddenForBloom", Section.IslandMore, Control.Switch),
        new("autohide.keepHiddenOnFlash", Section.IslandMore, Control.Switch),
        // 폴더
        new("folders.enabled", Section.Folders, Control.Switch), // off: the editor gives way to this switch alone
        new("folders.autoRunning", Section.Folders, Control.Running),
        new("folders.runningName", Section.Folders, Control.Running),
        new("folders.foldersPath", Section.FoldersMore, Control.Text),
        new("folders.mergeDelay", Section.FoldersMore, Control.Number),
        new("folders.popupScale", Section.FoldersMore, Control.Number),
        new("folders.showLabels", Section.FoldersMore, Control.Switch),
        new("folders.iconSize", Section.FoldersMore, Control.Number),
        new("folders.appSpacing", Section.FoldersMore, Control.Number),
        new("folders.popupGap", Section.FoldersMore, Control.Number),
        new("folders.cornerRadius", Section.FoldersMore, Control.Number),
        new("folders.cornerSmoothing", Section.FoldersMore, Control.Number),
    };

    public static IEnumerable<Entry> In(Section section) => Entries.Where(e => e.Section == section);

    /// The island and the add-on's own auto-hide move together in either mode.
    public static void SetIsland(AddonValues values, bool on)
    {
        values.Set("island.enabled", on);
        values.Set("autohide.enabled", on);
        // Older hosts only apply Windows' auto-hide at startup. New ones watch the pair themselves.
        TaskbarMode.SetAutoHide(values, on);
    }

    // Older builds expose pill.style. Its custom row in Look still handles those schemas.
    private static readonly HashSet<string> Mapped = Entries.Select(e => e.Key).Append("pill.style").ToHashSet();

    /// A setting of a newer add-on that this map has no line for yet: under its group's 자세히 (by the key's first part),
    /// drawn from the schema by its type, so an add-on update's settings can be changed before Bloom places them.
    public static IEnumerable<Entry> Unplaced(IEnumerable<string> keys, Section section, System.Func<string, string?> type) =>
        keys.Where(k => !Mapped.Contains(k) && MoreOf(k) == section)
            .Select(k => type(k) switch
            {
                "bool" => new Entry(k, section, Control.Switch),
                "choice" => new Entry(k, section, Control.Choice),
                "int" => new Entry(k, section, Control.Number),
                "text" => new Entry(k, section, Control.Text),
                _ => default,
            })
            .Where(e => e.Key is not null);

    private static Section? MoreOf(string key) => key[..System.Math.Max(0, key.IndexOf('.'))] switch
    {
        "pill" or "start" => Section.LookMore,
        "size" => Section.SizeMore,
        "tray" or "media" or "usage" or "calls" => Section.TrayMore,
        "island" or "autohide" => Section.IslandMore,
        "folders" => Section.FoldersMore,
        _ => null,
    };

    /// A monitor's own edge in pill.monitorEdges: 1 top, 2 bottom, 3 left, 4 right; 0 follows pill.edge, and so does any
    /// other number.
    public static int MonitorEdge(System.Text.Json.Nodes.JsonNode? edge) => Bloom.Addons.AddonSchema.Int(edge) is int e and >= 1 and <= 4 ? e : 0;

    /// pill.edge's value for an edge number (1 top, 2 bottom, 3 left, 4 right).
    public static string EdgeName(int edge) => edge switch { 1 => "top", 3 => "left", 4 => "right", _ => "bottom" };

    /// The edge every monitor without one of its own uses: pill.edge, or while that is "windows", Windows' own.
    public static int CommonEdge(Bloom.Addons.AddonValues v) => v.Text("pill.edge") switch
    {
        "top" => 1,
        "bottom" => 2,
        "left" => 3,
        "right" => 4,
        _ => WindowsEdge(),
    };

    /// Where Windows puts the taskbar: Explorer\Advanced's TaskbarLocation (0 left, 1 top, 2 right, 3 bottom), bottom
    /// when it is not there.
    public static int WindowsEdge()
    {
        try
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced");
            return k?.GetValue("TaskbarLocation") is int n ? n switch { 0 => 3, 1 => 1, 2 => 4, _ => 2 } : 2;
        }
        catch (System.Exception e) when (e is System.Security.SecurityException or System.IO.IOException or System.UnauthorizedAccessException)
        {
            return 2;
        }
    }

    /// Whether Windows shows a taskbar on every display (its "Show my taskbar on all displays"):
    /// Explorer\Advanced's MMTaskbarEnabled, on when it is not there (Windows' own default).
    public static bool TaskbarOnAllDisplays()
    {
        try
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced");
            return k?.GetValue("MMTaskbarEnabled") is not int n || n != 0;
        }
        catch (System.Exception e) when (e is System.Security.SecurityException or System.IO.IOException or System.UnauthorizedAccessException)
        {
            return true;
        }
    }

    /// Whether a monitor has a taskbar to draw on the map: with Windows' taskbar on the main display only
    /// (`allDisplays` false) just the main one, and while each monitor has its own edge (`own`) only one the add-on has
    /// a record for (`recorded`).
    public static bool HasTaskbar(bool primary, bool allDisplays, bool own, bool recorded) => (primary || allDisplays) && (!own || recorded);

    /// The edge a monitor's taskbar is on (1 top, 2 bottom, 3 left, 4 right): its own in pill.monitorEdges while the
    /// add-on can use it (PerMonitorEdges), else the common one. `id`: the monitor's AddonId, null for the common edge.
    public static int EdgeOf(Bloom.Addons.AddonValues v, string? id)
    {
        const string key = "pill.monitorEdges";
        if (id is not null && PerMonitorEdges(v) && v.Records(key).FirstOrDefault(r => string.Equals(r.id, id, System.StringComparison.OrdinalIgnoreCase)).id is { } own
            && MonitorEdge(v.Record(key, own, "edge")) is var e and > 0)
            return e;
        return CommonEdge(v);
    }

    /// The record of pill.monitorEdges a monitor answers to, null for none: the one under its id or, for an id derived
    /// another way (one side fell back to the GDI name, or read a cloned output through another path), under DISPLAY<n>,
    /// else the only one with the monitor's name that no other monitor answers to.
    public static string? RecordOf(Native.MonitorNames.Screen s, IReadOnlyList<Native.MonitorNames.Screen> screens, IReadOnlyList<(string id, string name)> records)
    {
        string? Find(string id) => records.FirstOrDefault(r => string.Equals(r.id, id, System.StringComparison.OrdinalIgnoreCase)).id;
        string? Direct(Native.MonitorNames.Screen x) => Find(x.Id) ?? Find("DISPLAY" + x.Number.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (Direct(s) is { } id) return id;
        if (s.Name.Length == 0) return null;
        var named = records.Where(r => r.name == s.Name && !screens.Any(o => o != s && Direct(o) == r.id)).ToList();
        return named.Count == 1 ? named[0].id : null;
    }

    /// PillBar reads its own device key even before an Explorer module has run. Seed only
    /// the selected monitor, never a disconnected display that happens to have the same name.
    public static string? MonitorKey(Bloom.Addons.AddonValues v, Native.MonitorNames.Screen s,
        IReadOnlyList<Native.MonitorNames.Screen> screens, IReadOnlyList<(string id, string name)> records) =>
        v.TaskbarRoute == Bloom.Addons.TaskbarMode.Route.Own
            ? s.Id.Length == 0 ? null : s.Id
            : RecordOf(s, screens, records);

    /// Moves the taskbar of the monitor `on` to an edge (1 top, 2 bottom, 3 left, 4 right): its own record while the add-on
    /// gives each monitor its edge, else pill.edge, which every monitor's taskbar follows.
    public static void Move(Bloom.Addons.AddonValues v, Native.MonitorNames.Screen? on, IReadOnlyList<Native.MonitorNames.Screen> screens, int edge)
    {
        const string key = "pill.monitorEdges";
        if (on is not null && PerMonitorEdges(v) && MonitorKey(v, on, screens, v.Records(key)) is { } id) v.SetRecord(key, id, "edge", System.Text.Json.Nodes.JsonValue.Create(edge));
        else v.Set("pill.edge", EdgeName(edge));
    }

    /// The part of the taskbar a setting belongs to in 작업표시줄 꾸미기, whose card has it or leads to it (세부 설정).
    public static string PartOf(string key) => key switch
    {
        "start.mode" or "search.hidden" => "start",
        "tray.clock" or "tray.clockFormat" => "clock",
        _ => key[..System.Math.Max(0, key.IndexOf('.'))] switch
        {
            "media" => "media",
            "usage" => "usage",
            "tray" or "calls" => "tray",
            "island" or "autohide" => "island",
            "folders" => "folder",
            _ => "bar",
        },
    };

    /// The fold (자세히) of the settings page with the rest of a part's settings.
    public static string FoldOf(string part) => part switch
    {
        "bar" or "start" => "look",
        "folder" => "folders",
        "island" => "island",
        _ => "tray",
    };

    /// Standalone reads taskbarEdges directly. The Explorer module needs to advertise support first.
    public static bool PerMonitorEdges(Bloom.Addons.AddonValues v) =>
        v.TaskbarRoute == Bloom.Addons.TaskbarMode.Route.Own && v.Get("pill.monitorEdges") is System.Text.Json.Nodes.JsonObject ||
        v.FileField("pill.monitorEdges", "perMonitorEdges") is System.Text.Json.Nodes.JsonValue j && j.GetValueKind() == System.Text.Json.JsonValueKind.True;

    /// Numbers the add-on reads as "not set" (its about texts say so): shown as words, never as the number.
    private static readonly Dictionary<string, int> Unset = new()
    {
        ["autohide.showDelay"] = -1,
        ["autohide.hideDelay"] = -1,
        ["autohide.animation"] = 0,
        ["island.width"] = 0,
    };

    /// The words for `value` when it is the key's "not set" number, else null.
    public static string? Special(string key, int value) => Unset.TryGetValue(key, out int u) && u == value
        ? key == "island.width" ? Tr("내용에 맞춤", "Fit to content") : Tr("Windows 기본", "Windows default")
        : null;

    /// The page's own name for an option whose schema name is a description (else null: the schema's name).
    public static string? OptionLabel(string key, string value) => (key, value) switch
    {
        ("pill.style", "bloom") => Tr("옅은 윤곽선", "Faint outline"),
        ("pill.style", "glass") => Tr("빛 받는 유리", "Lit glass"),
        ("pill.style", "windowGlass") => Tr("테두리 없음", "No border"),
        ("pill.edge", "windows") => Tr("Windows대로", "Follow Windows"),
        ("island.reveal", "hover") => Tr("포인터를 대면", "On hover"),
        ("island.reveal", "click") => Tr("클릭하면", "On click"),
        ("tray.clockFormat", "h24") => "21:41",
        ("tray.clockFormat", "h12") => Tr("오후 9:41", "9:41 PM"),
        _ => null,
    };

    /// 크기's presets: taskbar height, icon size, icon spacing. 크게 is the add-on's default look, 보통 Windows' own sizes.
    public static readonly (string key, int height, int icon, int spacing)[] Sizes =
    {
        ("s", 40, 20, 12),
        ("m", 48, 24, 20),
        ("l", 56, 32, 14),
    };
}
