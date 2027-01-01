using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Addons;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;
using Generation = Bloom.Addons.TaskbarState.Generation;

namespace Bloom.Ui;

/// 설정 > 애드온 > 작업표시줄 폴더: the taskbar as the mod sees it (a preview strip of the pins), the folders in a list beside
/// the one being edited — its name, icon, apps (dragged into order, taken out, added from the Start menu) and 폴더 풀기 —
/// a new folder, and the running folder. Each change goes to the bar that supplied the snapshot.
internal sealed class TaskbarEditor : Border
{
    /// What the editor was showing, kept across the page's rebuilds (each state.json change rebuilds it).
    internal sealed class Edit
    {
        public string? Selected; // a folder's name, Running, or null for the first folder
        public bool New;
        public string NewName = "";
        public readonly List<(string path, string name)> Picks = new();
        private (string path, Func<bool> current)? seed;
        public (string Folder, bool Delete)? Confirm;
        public string IconTab = "auto";
        public bool DarkTone = true;
        public string? Error;
        private int pending;
        private string? creating;
        private Generation? displayed;
        public bool Busy => pending > 0;

        /// The button and Enter ask the same question while the name is being typed.
        public bool CanMake(string name) => Picks.Count != 0 && !string.IsNullOrWhiteSpace(name);

        /// A visit to another folder leaves the whole draft in place. Back at New, Cancel returns to that folder.
        public void Visit(string? folder)
        {
            if (folder is not null) Selected = folder;
            New = folder is null;
            Confirm = null;
        }

        public void EndDraft()
        {
            New = false;
            NewName = "";
            seed = null;
            Picks.Clear();
        }

        /// Making a folder from an app starts a different draft, not a visit to the one being sent.
        public bool StartWith(string? file, string name, Func<bool>? current = null)
        {
            if (string.IsNullOrWhiteSpace(file) || current?.Invoke() == false) return false;
            if (creating is not null) NewName = "";
            creating = null;
            Picks.Clear();
            Picks.Add((file, name));
            seed = current is null ? null : (file, current);
            return true;
        }

        // The initial app can close or become another pin while the user types the name.
        public bool SelectionCurrent() => seed is not { } s || !Picks.Any(p => p.path == s.path) || s.current();

        /// A command on another folder may finish first. The draft stays disabled until all replies are in.
        public void BeginCommand(string? create)
        {
            pending++;
            if (create is not null) creating = create;
        }

        public void EndCommand(string? create, bool ok)
        {
            pending--;
            if (create is null || creating != create) return;
            creating = null;
            if (!ok) return;
            if (New) Selected = create;
            EndDraft();
        }

        /// A new state can replace the open folder with the first one. Its question must not move with it.
        public string? Follow(TaskbarState? state)
        {
            if (displayed != state?.Source) Confirm = null;
            displayed = state?.Source;
            string? folder = New ? null : Selected == Running ? Running
                : Selected is { } name && state?.Items.ContainsKey(name) == true ? name : state?.FolderNames.FirstOrDefault();
            if (Confirm is { } question && question.Folder != folder) Confirm = null;
            return folder;
        }

        // Consecutive edits by this editor form one history. Undo itself publishes a new
        // revision, so the next step can use it only if no other editor intervened.
        private sealed class History(Generation current)
        {
            public Generation Current = current;
        }

        private History? history;

        internal Func<Task<CommandResult>> Undo(Generation before, Generation after, Func<Generation, Task<CommandResult>> send)
        {
            if (history?.Current != before) history = new(after);
            var chain = history;
            chain.Current = after;
            return async () =>
            {
                var result = await send(chain.Current);
                if (result.Published is { } published) chain.Current = published;
                return result;
            };
        }
    }

    public const string Running = "\u0001running";

    private const string DragFormat = "Bloom.TaskbarApp";
    private (List<string> Order, string File)? dragging;

    private static readonly char[] Glyphs =
    {
        '\uE8B7', '\uE7FC', '\uE8D6', '\uE91B', '\uE715', '\uE774', '\uE943', '\uE821', '\uE80F', '\uEB51',
        '\uE734', '\uE8BD', '\uE714', '\uE8A5', '\uE8EF', '\uE713', '\uE7BF', '\uE70F', '\uE753', '\uE716',
    };

    private readonly Host host;
    private readonly Addon addon;
    private readonly AddonValues values;
    private readonly TaskbarState? state;
    private readonly Edit edit;
    private readonly string? current;
    private readonly bool readOnly;
    private readonly Action rebuild;

    /// Explorer's running-folder settings work offline. A switch to or from the
    /// standalone bar must finish before the card can change shared settings.
    internal bool SettingsLocked { get; }

    /// A command changed the folders: how to take that back, null when nothing does (작업표시줄 꾸미기's 되돌리기).
    public Action<Func<Task<CommandResult>>?>? Changed { get; init; }

    /// Runs a change of a setting (its key, the change) and draws this anew, in place of doing so here.
    public Action<string, Action>? Changes { get; init; }

    /// A snapshot must name the same receiver as both the selection and the running host.
    public static string? ReadOnlyWhy(Addon addon, TaskbarState? state, AddonStatus status) =>
        status is not { State: AddonState.Running, Note: not RunningNote.Native } || addon.Values is not { } v
            ? Tr("작업표시줄 꾸미기가 작동하는 동안 폴더를 고칠 수 있습니다", "Folders can be edited while taskbar styling is active")
        : state is null || !(state.Source is null ? TaskbarMode.WindowsHost(v.TaskbarRoute, status) : TaskbarMode.OwnHost(v.TaskbarRoute, status))
            ? Tr("작업표시줄에서 아직 폴더 정보가 오지 않았습니다", "Folder data has not arrived from the taskbar yet")
        : (state.Source is null ? addon.Commands.TimedOut : addon.Commands.OwnTimedOut)
            ? Tr("작업표시줄이 5초 안에 답하지 않아 지금은 볼 수만 있습니다", "Taskbar did not respond within 5s. Currently view-only")
        : state.Folders is { Enabled: false } || state.Source is not null && !v.Bool("folders.enabled")
            ? Tr("작업표시줄 폴더가 아직 켜지지 않았습니다", "Taskbar folders are not enabled yet")
        : null;

    /// `alone`: only the folder being edited, without the strip and the list (작업표시줄 꾸미기's card, where the taskbar
    /// itself is both).
    public TaskbarEditor(Host host, Addon addon, AddonValues values, TaskbarState? state, Edit edit, AddonStatus status, Action rebuild, bool alone = false)
    {
        this.host = host;
        this.addon = addon;
        this.values = values;
        this.state = state;
        this.edit = edit;
        current = edit.Follow(state);
        this.rebuild = rebuild;
        var readOnlyWhy = ReadOnlyWhy(addon, state, status);
        readOnly = readOnlyWhy is not null || state?.Source is not null &&
            (edit.Busy || alone && !edit.New && edit.Selected is not null && edit.Selected != current);
        SettingsLocked = readOnly && (state?.Source is not null || values.TaskbarRoute == TaskbarMode.Route.Own || status.Note == RunningNote.Own);
        Padding = new Thickness(14, 12, 14, 14);
        var root = new StackPanel();
        if (readOnlyWhy is not null) root.Children.Add(Note(readOnlyWhy, G.Lock, Theme.P.TextDim));
        if (edit.Busy) root.Children.Add(Note(Tr("작업표시줄에 보내는 중…", "Sending to taskbar…"), G.Sync, Theme.P.TextDim));
        else if (edit.Error is { } error) root.Children.Add(Note(error, G.Warning, Theme.P.Warn));
        if (alone)
        {
            Padding = new Thickness(0);
            root.Children.Add(Detail());
            Child = root;
            return;
        }
        if (state is not null) root.Children.Add(Preview());
        const double ListWidth = 200, Gap = 16, DetailWidth = 440;
        var grid = new FitGrid { Margin = new Thickness(0, 12, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ListWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var list = List();
        var detail = Detail();
        // Keep the name field, Apply and Change icon together at the window's least width.
        grid.Fit = width =>
        {
            bool beside = width >= ListWidth + Gap + DetailWidth;
            Grid.SetColumnSpan(list, beside ? 1 : 2);
            Grid.SetRow(detail, beside ? 0 : 1);
            Grid.SetColumn(detail, beside ? 1 : 0);
            Grid.SetColumnSpan(detail, beside ? 1 : 2);
            detail.Margin = beside ? new Thickness(Gap, 0, 0, 0) : new Thickness(0, Gap, 0, 0);
        };
        grid.Children.Add(list);
        grid.Children.Add(detail);
        root.Children.Add(grid);
        Child = root;
    }

    private static FrameworkElement Note(string text, char glyph, Brush brush)
    {
        var sp = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var g = Theme.Glyph(glyph, 12, brush);
        g.VerticalAlignment = VerticalAlignment.Center;
        g.Margin = new Thickness(0, 0, 8, 0);
        sp.Children.Add(g);
        var t = Theme.T(Hangul.KeepAll(text), Row.HomeRest, brush, Theme.Regular, false);
        t.TextWrapping = TextWrapping.Wrap;
        sp.Children.Add(t);
        return sp;
    }

    // ── the pieces drawn ────────────────────────────────────────────────────────────────────────
    private static FrameworkElement AppIcon(string? path, double size) =>
        path is { Length: > 0 } ? Icons.Build(IconSpec.Shell(path), size) : Icons.Tile(G.App, false, size);

    private FrameworkElement FolderIcon(string? name, double size)
    {
        // the add-on's clock tile in this theme's look: silver on a dark taskbar
        if (name == Running) return new Image { Source = FolderIconSet.Clock(Theme.P.Dark), Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        var f = name is null ? null : state?.Items.GetValueOrDefault(name);
        if (f?.Icon is { Kind: "file" or "themed", Path: { Length: > 0 } p }) return Icons.Build(IconSpec.Shell(p), size);
        // 앱 모음: the first four apps together on one tile, as the mod draws it
        var grid = new UniformGrid { Rows = 2, Columns = 2, Margin = new Thickness(size * 0.12) };
        foreach (var a in (f?.Apps ?? new()).Take(4))
        {
            var i = AppIcon(a.IconPath, size * 0.34);
            i.HorizontalAlignment = HorizontalAlignment.Center;
            grid.Children.Add(i);
        }
        return new SmoothBorder { Width = size, Height = size, CornerRadius = Radii.App(size), Background = Theme.P.Tile, Child = grid, VerticalAlignment = VerticalAlignment.Center };
    }

    /// The strip and the list point to the same open folder. Only the list adds a Tab stop for it.
    private static SmoothBorder Choice(SettingsNav nav, FrameworkElement face, string name, bool on, Action? pick, bool preview = false)
    {
        SmoothBorder item = pick is null ? new SmoothBorder() : new InvokeBorder(pick);
        item.Child = face;
        item.Height = Row.HomeHeight;
        item.CornerRadius = Radii.Row;
        item.Background = Brushes.Transparent;
        if (on) nav.Choose(item);
        if (item is InvokeBorder button)
        {
            AutomationProperties.SetName(button, name);
            if (on) AutomationProperties.SetItemStatus(button, Tr("선택됨", "Selected"));
            button.TakePointer(plane: !on);
            if (!preview) button.TakeKeyboard();
        }
        return item;
    }

    /// The pinned strip as the taskbar shows it; a folder in it is picked with a click.
    private FrameworkElement Preview()
    {
        const int Icon = 26, Slot = 42;
        var pill = new WrapPanel();
        var nav = new SettingsNav { Children = { pill } };
        if (values.Text("start.mode") == "bloom")
            pill.Children.Add(new Border { Width = Slot, Height = Row.HomeHeight, Child = Launcher.MarkImage(Icon), ToolTip = "Bloom" });
        foreach (var pin in state!.Pinned)
        {
            string? folder = pin.Kind switch { "folder" => pin.Name, "running" => Running, _ => null };
            if (pin.Kind == "running" && !values.Bool("folders.autoRunning")) continue;
            var icon = folder is null ? AppIcon(pin.Path is { Length: > 0 } ? pin.Path : pin.AppId is { Length: > 0 } id ? @"shell:AppsFolder\" + id : null, Icon) : FolderIcon(folder, Icon);
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            string name = folder == Running ? RunningName : pin.Name ?? "";
            var item = Choice(nav, icon, name, folder is not null && folder == current, folder is null ? null : () => Select(folder), preview: true);
            item.Width = Slot;
            item.ToolTip = name;
            pill.Children.Add(item);
        }
        var clock = Theme.Label(ClockText(values.Text("tray.clockFormat") == "h12"), TextSize.Small, Theme.P.TextDim);
        clock.Height = Row.HomeHeight;
        clock.Margin = new Thickness(10, 0, 6, 0);
        pill.Children.Add(clock);
        var bar = new SmoothBorder
        {
            Background = Theme.P.PaneBody,
            BorderBrush = Theme.P.PaneLine,
            BorderThickness = new Thickness(1),
            CornerRadius = Radii.Raised,
            Padding = new Thickness(8, 5, 8, 5),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = nav,
        };
        var hint = Faint(Tr("폴더를 누르면 아래에서 고칩니다", "Click a folder to edit it below"));
        hint.TextAlignment = TextAlignment.Center;
        hint.HorizontalAlignment = HorizontalAlignment.Center;
        hint.Margin = new Thickness(0, 10, 0, 0);
        var desk = new SmoothBorder { Background = Theme.P.ScreenDesk, CornerRadius = Radii.Raised, Padding = new Thickness(12, 18, 12, 18), Child = bar };
        return new StackPanel { Children = { desk, hint } };
    }

    /// The running folder's name. The schema's default is Korean: it stands for the word in the language shown, as on the
    /// taskbar.
    private string RunningName => values.Text("folders.runningName") is { Length: > 0 } n && n != values.Default("folders.runningName") ? n : DefaultRunningName;

    private static string DefaultRunningName => Tr("실행 중", "Running");

    /// The time as the taskbar writes it (the add-on's ClockText): this PC's short time pattern, in 12 hours with its
    /// AM/PM mark when tray.clockFormat says so, else in 24 hours without one.
    internal static string ClockText(bool twelve)
    {
        var culture = CultureInfo.CurrentCulture;
        string format = culture.DateTimeFormat.ShortTimePattern;
        if (twelve)
        {
            format = format.Replace('H', 'h');
            if (!format.Contains('t')) format = "tt " + format;
        }
        else
        {
            format = string.Join(' ', format.Replace("t", "").Replace('h', 'H').Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }
        return DateTime.Now.ToString(format, culture);
    }

    private static FrameworkElement ListRow(SettingsNav nav, FrameworkElement icon, string name, string end, bool on, Action? click)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        icon.Margin = new Thickness(0, 0, 10, 0);
        g.Children.Add(icon);
        var t = Theme.Label(name, Row.LinedSize, Theme.P.Text, ellipsis: true);
        Grid.SetColumn(t, 1);
        g.Children.Add(t);
        var c = Theme.Label(end, Row.HomeRest, Theme.P.TextFaint);
        c.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(c, 2);
        g.Children.Add(c);
        var b = Choice(nav, g, name, on, click);
        b.Padding = new Thickness(12, 0, 10, 0);
        b.Margin = new Thickness(0, 1, 0, 1);
        if (!on) AutomationProperties.SetItemStatus(b, end);
        b.ToolTip = name;
        return b;
    }

    private FrameworkElement List()
    {
        var sp = new StackPanel();
        var nav = new SettingsNav { Children = { sp } };
        foreach (string f in state?.FolderNames ?? [])
            sp.Children.Add(ListRow(nav, FolderIcon(f, 24), f, state!.Items[f].Apps.Count.ToString(CultureInfo.CurrentCulture), f == current, () => Select(f)));
        sp.Children.Add(ListRow(nav, Icons.Tile(G.Add, false, 24), Tr("새 폴더", "New folder"), "", edit.New, readOnly ? null : StartNew));
        var label = Theme.T(Tr("자동 폴더", "Auto folder"), Row.HomeRest, Theme.P.TextFaint);
        label.Margin = new Thickness(12, 12, 0, 4);
        sp.Children.Add(label);
        bool on = values.Bool("folders.autoRunning");
        sp.Children.Add(ListRow(nav, FolderIcon(Running, 24), RunningName, on ? (state?.Running?.Apps.Count ?? 0).ToString(CultureInfo.CurrentCulture) : Tr("꺼짐", "Off"), current == Running, () => Select(Running)));
        return nav;
    }

    private void Select(string folder)
    {
        edit.Visit(folder);
        rebuild();
    }

    private void StartNew()
    {
        edit.Visit(null);
        rebuild();
    }

    // ── the right side ──────────────────────────────────────────────────────────────────────────
    private FrameworkElement Detail()
    {
        if (edit.New) return NewFolder();
        if (current == Running)
        {
            var running = RunningDetail();
            running.IsEnabled = !SettingsLocked;
            return running;
        }
        if (current is null) return state is null ? Faint(Tr("작업표시줄 꾸미기가 작동하면 고정한 폴더가 여기에 보입니다", "Pinned folders appear here when taskbar styling is active")) : Empty();
        var d = FolderDetail(current);
        d.IsEnabled = !readOnly;
        return d;
    }

    private static TextBlock Faint(string text)
    {
        var t = Theme.T(Hangul.KeepAll(text), Row.HomeRest, Theme.P.TextFaint, Theme.Regular, false);
        t.TextWrapping = TextWrapping.Wrap;
        t.LineHeight = 18;
        return t;
    }

    private static Grid Head(FrameworkElement icon, FrameworkElement field, FrameworkElement? end)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        icon.Margin = new Thickness(0, 0, 14, 0);
        g.Children.Add(icon);
        Grid.SetColumn(field, 1);
        field.HorizontalAlignment = HorizontalAlignment.Left;
        g.Children.Add(field);
        if (end is not null)
        {
            end.VerticalAlignment = VerticalAlignment.Center;
            end.Margin = new Thickness(10, 0, 0, 0);
            Grid.SetColumn(end, 2);
            g.Children.Add(end);
        }
        return g;
    }

    private static FrameworkElement SubLine(string left, string right)
    {
        var g = new Grid { Margin = new Thickness(0, 16, 0, 8) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.Children.Add(Theme.T(left, TextSize.Row, Theme.P.Text, Theme.Semi));
        var r = Faint(right);
        r.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(r, 1);
        g.Children.Add(r);
        return g;
    }

    /// An app on its tile: the icon, the name under it, and (when given) the ✕ that takes it out.
    private static FrameworkElement AppTile(string? iconPath, string name, Action? takeOut, bool picked = false)
    {
        var sp = new StackPanel { Width = 78, Margin = new Thickness(0, 0, 6, 8) };
        var icon = AppIcon(iconPath, 40);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        sp.Children.Add(icon);
        var n = Theme.T(name, TextSize.Small, Theme.P.Text);
        n.TextTrimming = TextTrimming.CharacterEllipsis;
        n.TextAlignment = TextAlignment.Center;
        n.Margin = new Thickness(2, 6, 2, 0);
        sp.Children.Add(n);
        var cell = new Grid { ToolTip = name };
        cell.Children.Add(new SmoothBorder { CornerRadius = Radii.Row, Padding = new Thickness(0, 8, 0, 6), Background = !picked ? Brushes.Transparent : Theme.P.AccentSoft, Child = sp });
        if (picked)
        {
            var tick = Theme.Glyph(G.Check, 12, Theme.P.Text);
            tick.HorizontalAlignment = HorizontalAlignment.Right;
            tick.VerticalAlignment = VerticalAlignment.Top;
            tick.Margin = new Thickness(0, 6, 6, 0);
            cell.Children.Add(tick);
        }
        if (takeOut is not null)
        {
            var x = new InvokeBorder(takeOut) { Width = 24, Height = 24, CornerRadius = Radii.Control(24), Background = Theme.P.Btn, Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 10, 0), ToolTip = Tr("빼기", "Remove"), Child = Theme.Glyph(G.Close, 9, Theme.P.TextDim) };
            ((FrameworkElement)x.Child).HorizontalAlignment = HorizontalAlignment.Center;
            ((FrameworkElement)x.Child).VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(x, $"{name}, {x.ToolTip}"); // which app, for each of them has one
            x.TakeKeyboard();
            x.TakePointer();
            cell.Children.Add(x);
        }
        return cell;
    }

    private static FrameworkElement AddTile(string label, Action<FrameworkElement> open)
    {
        var sp = new StackPanel { Width = 78, Margin = new Thickness(0, 0, 6, 8) };
        var plus = new SmoothBorder { Width = 40, Height = 40, CornerRadius = Radii.Control(40), BorderBrush = Theme.P.EdgeStrong, BorderThickness = new Thickness(1), Child = Theme.Glyph(G.Add, 14, Theme.P.TextDim), HorizontalAlignment = HorizontalAlignment.Center };
        ((FrameworkElement)plus.Child).HorizontalAlignment = HorizontalAlignment.Center;
        ((FrameworkElement)plus.Child).VerticalAlignment = VerticalAlignment.Center;
        sp.Children.Add(plus);
        var n = Theme.T(label, TextSize.Small, Theme.P.TextDim);
        n.TextAlignment = TextAlignment.Center;
        n.Margin = new Thickness(0, 6, 0, 0);
        sp.Children.Add(n);
        InvokeBorder? tile = null;
        var b = tile = new InvokeBorder(() => open(tile!)) { CornerRadius = Radii.Row, Padding = new Thickness(0, 8, 0, 6), Cursor = Cursors.Hand, Background = Brushes.Transparent, Child = sp };
        AutomationProperties.SetName(b, label);
        b.TakeKeyboard();
        b.TakePointer(plane: true);
        return b;
    }

    /// Applying a name is local to its field, not the main step of the window.
    private static TextField FolderName(string value, Action<string> apply)
    {
        var field = new TextField(value, Tr("폴더 이름", "Folder name"), 140, button: false);
        field.Applied += apply;
        field.Children.Add(Button(Tr("적용", "Apply"), false, () => apply(field.Text)));
        return field;
    }

    private FrameworkElement FolderDetail(string folder)
    {
        var f = state!.Items[folder];
        var sp = new StackPanel();
        if (state.Source is not null && f.ReadOnly)
        {
            sp.Children.Add(Head(FolderIcon(folder, 48), Theme.Label(folder, Row.LinedSize, Theme.P.Text, ellipsis: true),
                Note(Tr("보기 전용", "Read-only"), G.Lock, Theme.P.TextDim)));
            var contents = new WrapPanel();
            foreach (var app in f.Apps) contents.Children.Add(AppTile(app.IconPath, app.Name, null));
            sp.Children.Add(contents);
            return sp;
        }
        var name = FolderName(folder, v =>
        {
            if (v.Length > 0 && v != folder) Send(TaskbarCommands.Rename(folder, v), Tr("이름 바꾸기", "Rename"), v, TaskbarCommands.Rename(v, folder), folder);
        });
        // the button's own click marks the press handled, so the popup opens from it (a second handler never hears it)
        SmoothBorder? iconButton = null;
        iconButton = ToolUi.TextButton(Tr("아이콘 바꾸기", "Change icon"), () => IconPopup(folder, iconButton!));
        sp.Children.Add(Head(FolderIcon(folder, 48), name, iconButton));
        sp.Children.Add(SubLine(Tr($"안의 앱 {f.Apps.Count}개", $"{f.Apps.Count} apps inside"), Tr("끌어서 순서를 바꿉니다", "Drag to reorder")));
        var apps = new WrapPanel();
        var files = f.Apps.Select(a => a.File ?? a.Name).ToList();
        foreach (var a in f.Apps)
        {
            string file = a.File ?? a.Name;
            var tile = AppTile(a.IconPath, a.Name, () => Send(TaskbarCommands.TakeOut(folder, file), Tr("앱 빼기", "Remove app"), folder));
            Draggable(tile, folder, file, files);
            apps.Children.Add(tile);
        }
        apps.Children.Add(AddTile(Tr("앱 추가", "Add app"), at => AppPopup(at, folder, path => Send(TaskbarCommands.Add(folder, path), Tr("앱 추가", "Add app"), folder))));
        sp.Children.Add(apps);
        if (edit.Confirm is { } pending)
        {
            bool delete = pending.Delete;
            string question = delete && state.Source is not null
                ? Tr($"\"{folder}\" 폴더를 작업표시줄에서 뺄까요? 안의 앱 고정도 함께 해제되지만, 원래 앱과 파일은 지워지지 않습니다.", $"Remove \"{folder}\" from the taskbar? Any apps inside will be unpinned too. Your apps and files won't be deleted.")
                : delete
                ? f.Apps.Count > 0
                    ? Tr($"‘{folder}’ 폴더를 지웁니다. 안의 앱 {f.Apps.Count}개도 작업표시줄에서 빠지고, 폴더는 휴지통으로 갑니다.", $"Delete folder ‘{folder}’? Its {f.Apps.Count} apps will also be unpinned from the taskbar, and the folder will be moved to the Recycle Bin.")
                    : Tr($"‘{folder}’ 폴더를 지웁니다. 폴더는 휴지통으로 갑니다.", $"Delete folder ‘{folder}’? The folder will be moved to the Recycle Bin.")
                : Tr($"‘{folder}’ 폴더를 풉니다. 안의 앱 {f.Apps.Count}개는 작업표시줄로 돌아갑니다.", $"Ungroup folder ‘{folder}’? Its {f.Apps.Count} apps will be returned to the taskbar.");
            var q = Theme.T(Hangul.KeepAll(question), Row.HomeRest, Theme.P.Text, ellipsis: false);
            q.TextWrapping = TextWrapping.Wrap;
            q.LineHeight = 18;
            q.Margin = new Thickness(0, 10, 0, 12);
            sp.Children.Add(q);
            var cancel = Button(Tr("취소", "Cancel"), delete, () =>
            {
                edit.Confirm = null;
                rebuild();
            });
            var confirm = (InvokeBorder)ActionButton.Make(delete ? Tr("폴더 지우기", "Delete folder") : Tr("풀기", "Ungroup"), delete ? ButtonTone.Plain : ButtonTone.Accent, () =>
            {
                edit.Confirm = null;
                edit.Selected = null;
                if (delete) Send(TaskbarCommands.Delete(folder), Tr("폴더 지우기", "Delete folder"), null);
                else Send(TaskbarCommands.Dissolve(folder), Tr("폴더 풀기", "Ungroup folder"), null);
            });
            confirm.TakeKeyboard();
            AutomationProperties.SetHelpText(confirm, question);
            sp.Children.Add(ActionButton.Line(cancel, confirm));
        }
        else
        {
            var foot = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            void Ask(string label, bool delete)
            {
                var b = ToolUi.TextButton(label, () =>
                {
                    edit.Confirm = (folder, delete);
                    rebuild();
                });
                b.Margin = new Thickness(0, 0, ActionButton.Gap, 0);
                foot.Children.Add(b);
            }
            if (f.Apps.Count > 0) Ask(Tr("폴더 풀기", "Ungroup folder"), delete: false);
            Ask(Tr("폴더 지우기", "Delete folder"), delete: true);
            var hint = Faint(state.Source is not null
                ? Tr("풀면 앱이 작업표시줄로 돌아가고, 폴더를 지우면 안의 앱도 함께 빠집니다. 어느 쪽도 원본은 지우지 않습니다.", "Ungroup moves apps back to the taskbar, while removing the folder unpins them too. Neither deletes your apps or files.")
                : f.Apps.Count > 0
                ? Tr("풀면 앱이 작업표시줄로 돌아가고, 지우면 앱도 빠집니다. 폴더는 휴지통으로 갑니다", "Ungrouping returns apps to the taskbar, and deleting removes them as well. The folder moves to the Recycle Bin")
                : Tr("빈 폴더는 지우면 작업표시줄에서 빠지고 휴지통으로 갑니다", "Deleting an empty folder removes it from the taskbar and moves it to the Recycle Bin"));
            hint.Margin = new Thickness(0, 8, 0, 0);
            sp.Children.Add(foot);
            sp.Children.Add(hint);
        }
        return sp;
    }

    // Only this list can reorder itself. A drag from another program, or from an old view of the
    // folder replaced during the drag, must not send a name to the taskbar.
    internal static string? DraggedFile((List<string> Order, string File)? source, List<string> order, string target, DragDropEffects allowed) =>
        source is { } d && d.Order == order && d.File != target && (allowed & DragDropEffects.Move) != 0 ? d.File : null;

    /// Drag an app onto another to put it before that one, or move it one place with Ctrl+Left/Right on its button.
    private void Draggable(FrameworkElement tile, string folder, string file, List<string> order)
    {
        if (tile is Grid cell && cell.Children[^1] is InvokeBorder button)
        {
            AutomationProperties.SetAcceleratorKey(button, "Ctrl+Left, Ctrl+Right");
            button.Tag = (Func<Key, bool>)(key =>
            {
                if (Keyboard.Modifiers != ModifierKeys.Control || key is not (Key.Left or Key.Right)) return false;
                int i = order.IndexOf(file), j = i + (key == Key.Left ? -1 : 1);
                if (i < 0 || j < 0 || j >= order.Count) return true;
                var next = new List<string>(order);
                (next[i], next[j]) = (next[j], next[i]);
                Send(TaskbarCommands.Order(folder, next), Tr("순서 바꾸기", "Reorder"), folder, TaskbarCommands.Order(folder, order), folder);
                return true;
            });
        }
        Point? from = null;
        tile.PreviewMouseLeftButtonDown += (_, e) => from = e.GetPosition(tile);
        tile.PreviewMouseLeftButtonUp += (_, _) => from = null;
        tile.MouseMove += (_, e) =>
        {
            if (from is not { } start || e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(tile) - start).Length < 6) return;
            from = null;
            dragging = (order, file);
            try
            {
                DragDrop.DoDragDrop(tile, new DataObject(DragFormat, file), DragDropEffects.Move);
            }
            finally
            {
                dragging = null;
            }
        };
        tile.AllowDrop = true;
        tile.DragOver += (_, e) =>
        {
            e.Effects = DraggedFile(dragging, order, file, e.AllowedEffects) is not null ? DragDropEffects.Move : DragDropEffects.None;
            e.Handled = true;
        };
        tile.Drop += (_, e) =>
        {
            e.Handled = true;
            e.Effects = DragDropEffects.None;
            if (DraggedFile(dragging, order, file, e.AllowedEffects) is not { } moved) return;
            var next = new List<string>(order);
            next.Remove(moved);
            next.Insert(next.IndexOf(file), moved);
            Send(TaskbarCommands.Order(folder, next), Tr("순서 바꾸기", "Reorder"), folder, TaskbarCommands.Order(folder, order), folder);
            e.Effects = DragDropEffects.Move;
        };
    }

    private FrameworkElement NewFolder()
    {
        var sp = new StackPanel();
        var name = new TextField(edit.NewName, Tr("폴더 이름", "Folder name"), 140, button: false); // 만들기 takes the name
        name.Applied += _ => Make();
        sp.Children.Add(Head(Icons.Tile(G.Add, false, 48), name, null));
        int n = edit.Picks.Count;
        sp.Children.Add(SubLine(Tr("넣을 앱을 고르세요", "Select apps to include"), n > 0 ? Tr($"{n}개 고름", $"{n} selected") : Tr("하나 이상", "Select at least one")));
        var apps = new WrapPanel();
        // the pinned apps first (a click picks or unpicks), then what was picked from the Start menu
        var pool = (state?.Pinned ?? new()).Where(p => p.Kind == "app" && p.Path is { Length: > 0 }).Select(p => (path: p.Path!, name: p.Name ?? Path.GetFileNameWithoutExtension(p.Path!))).ToList();
        foreach (var pick in edit.Picks.Where(p => !pool.Any(q => q.path == p.path))) pool.Add(pick);
        foreach (var (path, label) in pool)
        {
            bool on = edit.Picks.Any(p => p.path == path);
            var tile = new InvokeBorder(() =>
            {
                if (on) edit.Picks.RemoveAll(p => p.path == path);
                else edit.Picks.Add((path, label));
                rebuild();
            })
            { IsOn = () => on, CornerRadius = Radii.Row, Child = AppTile(path, label, null, on) };
            AutomationProperties.SetName(tile, label);
            tile.TakePointer();
            tile.TakeKeyboard();
            apps.Children.Add(tile);
        }
        apps.Children.Add(AddTile(Tr("앱 추가", "Add app"), at => AppPopup(at, null, path =>
        {
            if (!edit.Picks.Any(p => p.path == path)) edit.Picks.Add((path, host.Apps.Apps.FirstOrDefault(a => a.Path == path)?.Name ?? Path.GetFileNameWithoutExtension(path)));
            rebuild();
        })));
        sp.Children.Add(apps);
        var foot = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var hint = Faint(Tr("고정한 앱과 시작 메뉴의 앱을 넣을 수 있습니다", "You can add pinned apps and apps from the Start menu"));
        hint.VerticalAlignment = VerticalAlignment.Center;
        foot.Children.Add(hint);
        var cancel = Button(Tr("취소", "Cancel"), false, () =>
        {
            edit.EndDraft();
            rebuild();
        });
        bool CanMake() => edit.CanMake(name.Text) && (state?.Source is null || edit.Picks.All(p =>
            !p.path.StartsWith(@"shell:AppsFolder\", StringComparison.OrdinalIgnoreCase) || state.PinnedApp(p.path)));
        void Make()
        {
            if (edit.Busy || !CanMake()) return;
            if (!edit.SelectionCurrent())
            {
                edit.Error = ErrorText(Tr("새 폴더", "New folder"), "conflict");
                rebuild();
                return;
            }
            string typed = name.Text;
            Send(TaskbarCommands.Create(typed, edit.Picks.Select(p => p.path)), Tr("새 폴더", "New folder"), null, create: typed);
        }
        var make = Button(Tr("만들기", "Create"), true, Make);
        void FollowName()
        {
            make.IsEnabled = CanMake();
            make.Opacity = make.IsEnabled ? 1 : ButtonLook.Unusable;
        }
        name.Input.TextChanged += (_, _) =>
        {
            edit.NewName = name.Text; // the page is built again whenever the taskbar's apps change
            FollowName();
        };
        FollowName();
        var buttons = ActionButton.Line(cancel, make);
        buttons.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(buttons, 1);
        foot.Children.Add(buttons);
        sp.Children.Add(foot);
        sp.IsEnabled = !readOnly && !edit.Busy;
        return sp;
    }

    /// The running folder: its switch and name are settings of the add-on (values), not commands, and work offline too.
    private FrameworkElement RunningDetail()
    {
        var sp = new StackPanel();
        bool on = values.Bool("folders.autoRunning");
        var name = FolderName(RunningName, v =>
        {
            Set("folders.runningName", () => values.Set("folders.runningName", v.Length > 0 && v != DefaultRunningName ? v : values.Default("folders.runningName"))); // empty: the default name
        });
        var sw = new Switch(on) { Cursor = Cursors.Hand, ToolTip = Tr("실행 중 폴더 쓰기", "Use Running folder") };
        void Toggle() => Set("folders.autoRunning", () => values.Set("folders.autoRunning", !on));
        sw.Bind((string)sw.ToolTip, Toggle);
        TutorialParts.Focusable(sw, Toggle, Radii.Grown(sw.CornerRadius, 2), enter: true);
        sp.Children.Add(Head(FolderIcon(Running, 48), name, sw));
        var about = Faint(Tr("고정하지 않고 켠 앱 가운데 어느 폴더에도 없는 앱을 이 폴더에 모읍니다. 앱을 끄면 빠지고, 그런 앱이 없으면 작업표시줄에서 폴더도 사라집니다.", "Collects unpinned running apps that aren't in any folder. Apps leave when closed, and the folder disappears when empty."));
        about.Margin = new Thickness(0, 14, 0, 0);
        sp.Children.Add(about);
        var apps = state?.Running?.Apps ?? new();
        sp.Children.Add(SubLine(Tr("지금 들어 있는 앱", "Current apps"), on ? Tr($"{apps.Count}개", $"{apps.Count}") : Tr("꺼짐", "Off")));
        if (on)
        {
            var wrap = new WrapPanel();
            foreach (var a in apps) wrap.Children.Add(AppTile(a.IconPath, a.Name, null));
            sp.Children.Add(wrap);
        }
        else sp.Children.Add(Faint(Tr("꺼 두면 고정하지 않은 앱이 Windows처럼 따로 버튼을 만듭니다.", "When off, unpinned running apps appear as separate buttons on the taskbar like standard Windows.")));
        return sp;
    }

    private void Set(string key, Action change)
    {
        if (SettingsLocked || (state?.Source is { } expected ? Current() != expected : values.TaskbarRoute == TaskbarMode.Route.Own))
        {
            rebuild();
            return;
        }
        if (Changes is { } through)
        {
            through(key, change);
            return;
        }
        change();
        Settings.Save();
        rebuild();
    }

    private FrameworkElement Empty()
    {
        var words = new EmptyWords(G.Folder, Tr("만든 폴더 없음", "No folders yet"),
            Tr("앱을 고르거나, 작업표시줄에서 앱을 다른 앱 위로 끌어 폴더를 만드세요", "Select apps, or drag one app onto another on the taskbar, to make a folder"));
        var empty = new EmptyState(words, step => step.Run()) { Margin = new Thickness(0, 18, 0, 18) };
        if (!readOnly)
        {
            // Enter belongs to the focused control here, not to the empty state of the whole page.
            var next = (InvokeBorder)ActionButton.Quiet(Tr("새 폴더", "New folder"), null, StartNew);
            next.HorizontalAlignment = HorizontalAlignment.Center;
            next.Margin = new Thickness(0, 16, 0, 0);
            next.TakeKeyboard();
            empty.Children.Add(next);
        }
        return empty;
    }

    private static InvokeBorder Button(string label, bool primary, Action click)
    {
        var button = (InvokeBorder)ActionButton.Make(label, primary, click);
        button.TakeKeyboard();
        return button;
    }

    // ── popups ──────────────────────────────────────────────────────────────────────────────────
    private static (LightPopup popup, StackPanel body) Pop(FrameworkElement under, double width, bool rows = false)
    {
        var body = new StackPanel();
        KeyboardNavigation.SetTabNavigation(body, KeyboardNavigationMode.Cycle);
        var card = rows ? MenuCard.Rows(body, width: width) : MenuCard.Make(body, new Thickness(12), width: width);
        var popup = new LightPopup { Child = card, PlacementTarget = under, Placement = PlacementMode.Bottom, HorizontalOffset = -MenuCard.Room.Left };
        body.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            popup.IsOpen = false;
            under.Focus();
        };
        return (popup, body);
    }

    /// The Start menu's apps to add: only those with a shortcut file can go into a folder (the mod copies it); the
    /// others, and apps already in a folder, are shown dimmed with why.
    private void AppPopup(FrameworkElement under, string? folder, Action<string> picked)
    {
        var (popup, body) = Pop(under, 320, rows: true);
        body.Children.Add(MenuLine.Search(Tr("검색", "Search"), out var search));
        search.Tag = (Func<Key, bool>)(_ => false); // the page leaves the caret's keys to the field
        string title = Tr("시작 메뉴의 앱", "Start Menu Apps");
        AutomationProperties.SetName(search, title);
        body.Children.Add(MenuLine.Section(title));
        var list = new StackPanel();
        var scroll = PickerSpace.Scroller(list);
        scroll.MaxHeight = 300;
        body.Children.Add(scroll);
        var choices = new List<Row>();
        string Where(AppEntry a)
        {
            string file = Path.GetFileName(a.Path);
            foreach (var (n, f) in state?.Items ?? new())
                if (f.Apps.Any(x => string.Equals(x.File, file, StringComparison.OrdinalIgnoreCase) || string.Equals(x.Path, a.Path, StringComparison.OrdinalIgnoreCase)))
                    return n == folder ? Tr("이 폴더에 있음", "In this folder") : Tr($"{n}에 있음", $"In {n}");
            return a.Source == "lnk" || a.Source == "uwp" && state?.PinnedApp(a.Path) == true ? "" : Tr("바로 가기 없음", "No shortcut");
        }
        void Fill()
        {
            list.Children.Clear();
            choices.Clear();
            scroll.ScrollToTop();
            var q = new Query(search.Text.Trim());
            foreach (var a in host.Apps.Apps.Where(a => q.Raw.Length == 0 || Matcher.Score(q, a.Match) > 0).OrderBy(a => a.Name, StringComparer.CurrentCulture).Take(200))
            {
                string why = Where(a);
                bool can = why.Length == 0;
                var note = can ? null : PickerSpace.Note(why);
                if (note is not null) note.MaxWidth = 136; // keep the app name even beside a long folder name
                var row = MenuLine.Make(list, a.Name, lead: AppIcon(a.Path, 20), tail: note, note: why);
                row.IsEnabled = can;
                row.Opacity = can ? 1 : ButtonLook.Unusable;
                row.ToolTip = can ? a.Name : $"{a.Name}\n{why}";
                ToolTipService.SetShowOnDisabled(row, true);
                if (can)
                {
                    void Pick()
                    {
                        popup.IsOpen = false;
                        picked(a.Path);
                    }
                    row.Clicked = Pick;
                    row.IsKeyboardFocusedChanged += (_, _) => row.Selected = row.IsKeyboardFocused;
                    TutorialParts.TabStop(row, Radii.Row);
                    TutorialParts.Keys(row, Pick, enter: true);
                    choices.Add(row);
                }
                list.Children.Add(row);
            }
        }
        search.TextChanged += (_, _) => Fill();
        body.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Up or Key.Down) || Keyboard.Modifiers != ModifierKeys.None || choices.Count == 0) return;
            int i = choices.FindIndex(row => row.IsKeyboardFocused);
            choices[MenuSelection.Step(i, choices.Count, e.Key == Key.Down)].Focus();
            e.Handled = true;
        };
        Fill();
        popup.IsOpen = true;
        search.Focus();
    }

    /// 아이콘 바꾸기: 앱 모음 (the apps drawn together), 아이콘 (the set, in the look of Bloom's theme here and in both
    /// looks on the taskbar), 기호 (a symbol on a light or dark tile, made into an .ico here), 파일 (an .ico, .png, .exe or
    /// .dll of the user's).
    private void IconPopup(string folder, FrameworkElement under)
    {
        var (popup, body) = Pop(under, 330);
        var tabs = new Segmented(new[] { ("auto", Tr("앱 모음", "App grid")), ("set", Tr("아이콘", "Icon")), ("glyph", Tr("기호", "Symbol")), ("file", Tr("파일", "File")) }, edit.IconTab) { HorizontalAlignment = HorizontalAlignment.Left };
        tabs.TakeKeyboard(arrows: true);
        body.Children.Add(tabs);
        var inner = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        body.Children.Add(inner);
        void Show()
        {
            inner.Children.Clear();
            switch (edit.IconTab)
            {
                case "auto":
                    var a = Faint(Tr("안의 앱 넷을 모아 보입니다. 앱 순서를 바꾸면 아이콘도 따라 바뀝니다.", "Shows a 2×2 grid of the first four apps. Reordering the apps updates the folder icon."));
                    inner.Children.Add(a);
                    var use = Button(Tr("앱 모음으로", "Use app grid"), true, () =>
                    {
                        popup.IsOpen = false;
                        ChangeIcon(folder, TaskbarCommands.IconAuto(folder));
                    });
                    use.HorizontalAlignment = HorizontalAlignment.Left;
                    use.Margin = new Thickness(0, 10, 0, 0);
                    inner.Children.Add(use);
                    break;
                case "set":
                    var set = new WrapPanel();
                    foreach (string name in FolderIconSet.Names)
                    {
                        // the look this theme's taskbar gets: silver on a dark one
                        var b = new InvokeBorder(() =>
                        {
                            popup.IsOpen = false;
                            UseSet(folder, name);
                        })
                        { Width = 40, Height = 40, Margin = new Thickness(0, 0, 4, 4), Background = Brushes.Transparent, Child = new Image { Source = FolderIconSet.Image(name, Theme.P.Dark), Width = 38, Height = 38 } };
                        AutomationProperties.SetName(b, name);
                        b.TakePointer();
                        b.TakeKeyboard();
                        set.Children.Add(b);
                    }
                    inner.Children.Add(set);
                    var s = Faint(Tr("작업표시줄 테마에 따라 밝은 판과 어두운 판이 바뀝니다.", "Switches between light and dark plates based on the taskbar theme."));
                    s.Margin = new Thickness(0, 6, 0, 0);
                    inner.Children.Add(s);
                    break;
                case "glyph":
                    var grid = new WrapPanel();
                    foreach (char g in Glyphs)
                    {
                        var b = new InvokeBorder(() =>
                        {
                            popup.IsOpen = false;
                            UseGlyph(folder, g);
                        })
                        { Width = 34, Height = 34, CornerRadius = Radii.App(34), Margin = new Thickness(0, 0, 6, 6), Background = Theme.P.Tile, Child = Theme.Glyph(g, 15, Theme.P.Text) };
                        AutomationProperties.SetName(b, $"{Tr("기호", "Symbol")} U+{(int)g:X4}");
                        b.TakePointer();
                        b.TakeKeyboard();
                        ((FrameworkElement)b.Child).HorizontalAlignment = HorizontalAlignment.Center;
                        ((FrameworkElement)b.Child).VerticalAlignment = VerticalAlignment.Center;
                        grid.Children.Add(b);
                    }
                    inner.Children.Add(grid);
                    var tone = new Segmented(new[] { ("light", Tr("밝은 바탕", "Light plate")), ("dark", Tr("어두운 바탕", "Dark plate")) }, edit.DarkTone ? "dark" : "light") { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) };
                    tone.Picked += v => edit.DarkTone = v == "dark";
                    tone.TakeKeyboard(arrows: true);
                    inner.Children.Add(tone);
                    break;
                default:
                    var pick = Button(Tr("파일 고르기", "Choose file"), true, () =>
                    {
                        popup.IsOpen = false;
                        UseFile(folder);
                    });
                    pick.HorizontalAlignment = HorizontalAlignment.Left;
                    inner.Children.Add(pick);
                    var f = Faint(Tr(".ico, .png, .exe, .dll 파일의 아이콘을 씁니다.", "Uses an icon from an .ico, .png, .exe, or .dll file."));
                    f.Margin = new Thickness(0, 10, 0, 0);
                    inner.Children.Add(f);
                    break;
            }
        }
        tabs.Picked += v =>
        {
            edit.IconTab = v;
            Show();
        };
        Show();
        popup.IsOpen = true;
        tabs.FocusChosen();
    }

    private string IconDir => Path.Combine(addon.DataDir, "icons");

    /// Both looks of the set's icon `name`: silver for a dark taskbar, graphite for a light one.
    private void UseSet(string folder, string name)
    {
        try
        {
            string dark = IconFile.Save(IconDir, "set", IconFile.SetIcon(name, true));
            string light = IconFile.Save(IconDir, "set", IconFile.SetIcon(name, false));
            ChangeIcon(folder, TaskbarCommands.IconThemed(folder, dark, light));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Fail(Tr("아이콘 바꾸기", "Change icon"), "failed", e);
        }
    }

    private void UseGlyph(string folder, char glyph)
    {
        try
        {
            string file = IconFile.Save(IconDir, "glyph", IconFile.Glyph(glyph, edit.DarkTone));
            ChangeIcon(folder, TaskbarCommands.IconFile(folder, file, 0));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Fail(Tr("아이콘 바꾸기", "Change icon"), "failed", e);
        }
    }

    private void UseFile(string folder)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = Tr("폴더 아이콘", "Folder Icon"),
            Filter = Tr("아이콘 (*.ico;*.png;*.exe;*.dll)|*.ico;*.png;*.exe;*.dll", "Icon (*.ico;*.png;*.exe;*.dll)|*.ico;*.png;*.exe;*.dll"),
        };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        try
        {
            string file = dlg.FileName.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? IconFile.Save(IconDir, "picture", IconFile.FromPicture(dlg.FileName)) : dlg.FileName;
            ChangeIcon(folder, TaskbarCommands.IconFile(folder, file, 0));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException)
        {
            Fail(Tr("아이콘 바꾸기", "Change icon"), "badArgs", e);
        }
    }

    /// Shows the icon `command` names, the one there now kept to come back to.
    private void ChangeIcon(string folder, (string, JsonObject) command) => Send(command, Tr("아이콘 바꾸기", "Change icon"), folder, Changed is null ? null : IconNow(folder), folder);

    /// The command that brings back the folder's icon as it is now; null when it can't be read. The add-on clears away an
    /// icon of its own once another is used, so a copy is kept here.
    private (string, JsonObject)? IconNow(string folder)
    {
        const string DarkEnd = ".dark.ico", LightEnd = ".light.ico";
        if (state?.Items.GetValueOrDefault(folder)?.Icon is not { } icon) return null;
        if (icon is { Kind: "themed", Dark: { Length: > 0 } dark, Light: { Length: > 0 } light })
            return TaskbarCommands.IconThemed(folder, dark, light);
        if (icon.Kind == "auto" || icon.Path is not { Length: > 0 } path) return TaskbarCommands.IconAuto(folder);
        string Kept(string file) => IconFile.Save(IconDir, "kept", File.ReadAllBytes(file));
        try
        {
            string? pair = path.EndsWith(DarkEnd, StringComparison.OrdinalIgnoreCase) ? path[..^DarkEnd.Length] : path.EndsWith(LightEnd, StringComparison.OrdinalIgnoreCase) ? path[..^LightEnd.Length] : null;
            if (pair is not null && File.Exists(pair + DarkEnd) && File.Exists(pair + LightEnd)) return TaskbarCommands.IconThemed(folder, Kept(pair + DarkEnd), Kept(pair + LightEnd));
            return path.EndsWith(".ico", StringComparison.OrdinalIgnoreCase) ? TaskbarCommands.IconFile(folder, Kept(path), 0) : TaskbarCommands.IconFile(folder, path, icon.Index);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("taskbar icon", e);
            return null;
        }
    }

    private void Fail(string what, string error, Exception e)
    {
        Log.Error("taskbar icon", e);
        edit.Error = ErrorText(what, error);
        rebuild();
    }

    // ── commands ────────────────────────────────────────────────────────────────────────────────
    private Generation? Current()
    {
        if (!AddonHub.Offered || addon.QaStatus is not null || !ReferenceEquals(addon, AddonHub.Taskbar) ||
            !ReferenceEquals(addon.Values, values) || !addon.On || !values.Bool("folders.enabled")) return null;
        var status = addon.Status();
        if (!TaskbarMode.OwnHost(values.TaskbarRoute, status)) return null;
        return addon.State(status) is { Folders.Enabled: true } now ? now.Source : null;
    }

    // Keep the destination captured by this view, even when a second window switches modes.
    private Task<CommandResult> SendToBar((string, JsonObject) command, Generation? expected)
    {
        if (!readOnly && state is not null)
        {
            if (state.Source is not null && expected is { } shown) return addon.Commands.SendOwn(command, shown, Current);
            if (state.Source is null && expected is null && TaskbarMode.CanUseWindowsHost(values)) return addon.Commands.Send(command);
        }
        return Task.FromResult(new CommandResult(false, "failed"));
    }

    /// Sends the command that undoes one; `was`: the folder it is about, by the name it has again.
    private async Task<CommandResult> TakeBack((string, JsonObject) undo, string? was, Generation? expected)
    {
        var r = await SendToBar(undo, expected);
        if (r.Ok) edit.Selected = was;
        else edit.Error = ErrorText(Tr("되돌리기", "Undo"), r.Error);
        return r;
    }

    /// Sends a command and shows its outcome; `select`: the folder to show once it is done; `back`:
    /// the command that takes it back, and `was` the folder's name before; `create`: the name of the draft sent.
    private async void Send((string, JsonObject) command, string what, string? select, (string, JsonObject)? back = null, string? was = null, string? create = null)
    {
        edit.BeginCommand(create);
        edit.Error = null;
        bool ok = false;
        try
        {
            rebuild();
            var r = await SendToBar(command, state?.Source);
            ok = r.Ok;
            edit.Error = r.Ok ? null : ErrorText(what, r.Error);
            if (r.Ok && select is not null) edit.Selected = select;
            if (r.Ok && Changed is { } changed)
            {
                if (back is not { } undo) changed(null);
                else if (state?.Source is not { } before) changed(() => TakeBack(undo, was, null));
                else if (r.Published is { } after) changed(edit.Undo(before, after, expected => TakeBack(undo, was, expected)));
                else changed(null);
            }
        }
        catch (Exception e)
        {
            Log.Error("taskbar command", e);
            edit.Error = ErrorText(what, null);
        }
        finally
        {
            edit.EndCommand(create, ok);
            rebuild();
        }
    }

    /// "<what> 실패 · <why>", the why from the mod's error.
    public static string ErrorText(string what, string? error)
    {
        if (error == "conflict") return Tr("폴더나 고정 목록이 바뀌어 저장하지 못했습니다. 최신 목록에서 다시 시도해 주세요.", "Couldn't save because your folders or pinned list changed. Try again with the latest list.");
        string why = error switch
        {
            "foldersOff" => Tr("작업표시줄 폴더가 꺼져 있습니다", "Taskbar folders are disabled"),
            "noFolder" => Tr("폴더를 찾지 못했습니다", "Folder not found"),
            "exists" => Tr("같은 이름의 폴더가 이미 있습니다", "A folder with this name already exists"),
            "badName" => Tr("폴더 이름에 쓸 수 없는 글자가 있습니다", "Folder name contains invalid characters"),
            "notFound" => Tr("앱이나 항목을 찾지 못했습니다", "App or item not found"),
            CommandResult.Timeout => Tr("작업표시줄이 5초 안에 답하지 않았습니다", "Taskbar did not respond within 5 seconds"),
            _ => Tr("작업표시줄이 명령을 처리하지 못했습니다", "Taskbar could not process the command"),
        };
        return Tr($"{what} 실패, {why}", $"{what} failed, {why}");
    }
}
