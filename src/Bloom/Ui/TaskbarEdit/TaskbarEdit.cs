using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Bloom.Addons;
using Bloom.App;
using Bloom.Core;
using Bloom.Native;

namespace Bloom.Ui;

/// 작업표시줄 꾸미기: the taskbar the pointer's monitor has, held out under outlines of its parts (TaskbarOutlines), and beside
/// it one card (TaskbarEditCard) with what can be put on and taken off, the settings of the part chosen, 되돌리기 and 완료.
/// Every change is a setting the settings page has too, so the taskbar follows as it does from there. One at a time; the
/// taskbar is let go as it closes. Without an answer from the add-on the settings page opens instead.
internal sealed class TaskbarEdit
{
    /// Its key for `--settings-page` (SettingsHandoff), which the add-on's folder menu opens it with.
    public const string PageKey = "taskbar-edit";

    /// The parts that are there whether or not the taskbar has them: a folder being made.
    public const string NewFolder = "folder.new";

    /// How often the taskbar is looked for again after it went away, and how many times. Explorer makes a taskbar anew
    /// when it moves to a side of the screen.
    private static readonly TimeSpan SeekEvery = TimeSpan.FromMilliseconds(500);

    private const int Seeks = 10;

    /// The part that is the whole taskbar (TaskbarPart.Id).
    private const string Whole = "bar";

    /// The card moves out of the way of a taskbar that has grown this long after the last change.
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(350);

    private static TaskbarEdit? open;

    private readonly IntPtr monitor;
    private readonly DispatcherTimer seek = new() { Interval = SeekEvery }, settle = new() { Interval = Settle };
    private readonly TaskbarEditHistory history;
    private readonly TaskbarEditSheet sheet;
    private readonly TaskbarOutlines outlines;
    private readonly TaskbarEditCard card;
    private TaskbarLink? link;
    private int seeks;
    private bool shown, over;

    public Host Host { get; }
    public Addon Addon { get; }
    public AddonSchema Schema { get; }
    public AddonValues Values { get; }

    /// What is being changed: the taskbar or its island, and the part of it (a TaskbarPart's id and name; "" for none).
    public TaskbarView View { get; private set; }
    public string Part { get; private set; } = Whole;
    public string PartName { get; private set; } = "";

    /// Where the taskbar's parts are, as last told.
    public TaskbarLayout? Layout { get; private set; }

    /// The folder editor's half-done steps, across the card's rebuilds.
    public TaskbarEditor.Edit Folder { get; } = new();

    public bool CanUndo => history.Any;

    /// Opens it on the taskbar of the pointer's monitor or of the one `--display` names, as the launcher does (the main one
    /// when that monitor has none), or brings the open one forward.
    public static void Open(Host host)
    {
        if (open is { } now)
        {
            now.card.Activate();
            return;
        }
        var addon = AddonHub.Taskbar;
        if (!AddonHub.Offered || addon.Values?.TaskbarRoute == TaskbarMode.Route.Native || addon.Status().Note == RunningNote.Native)
        {
            host.OpenSettings(SettingsView.AddonPageKey(addon.Id));
            return;
        }
        Win32.GetCursorPos(out var p);
        IntPtr monitor = host.Opt.Display is { } d ? Launcher.Monitors().ElementAtOrDefault(d - 1) : Win32.MonitorFromPoint(p, Win32.MONITOR_DEFAULTTONEAREST);
        IntPtr taskbar = TaskbarWindows.WindowOn(addon, monitor);
        if (taskbar == IntPtr.Zero)
        {
            monitor = Win32.MonitorFromPoint(default, Win32.MONITOR_DEFAULTTOPRIMARY);
            taskbar = TaskbarWindows.WindowOn(addon, monitor);
        }
        if (taskbar == IntPtr.Zero || addon is not { Schema: { } schema, Values: { } values })
        {
            host.OpenSettings(SettingsView.AddonPageKey(addon.Id));
            return;
        }
        open = new TaskbarEdit(host, addon, schema, values, monitor);
        open.Ask(taskbar);
    }

    /// Ends it, as Bloom does.
    public static void Quit() => open?.Close();

    /// QA: one that never asks a taskbar, over a layout made by hand.
    internal static TaskbarEdit ForQa(Host host, Addon addon, AddonSchema schema, AddonValues values, TaskbarLayout layout)
    {
        var edit = new TaskbarEdit(host, addon, schema, values, IntPtr.Zero, layout.View) { Layout = layout };
        edit.history.Begin();
        return edit;
    }

    private TaskbarEdit(Host host, Addon addon, AddonSchema schema, AddonValues values, IntPtr monitor, TaskbarView view = TaskbarView.Bar)
    {
        View = view;
        Host = host;
        Addon = addon;
        Schema = schema;
        Values = values;
        this.monitor = monitor;
        // not the ones that follow Bloom's own theme, glass and style, nor the records the add-on keeps for itself
        history = new TaskbarEditHistory(values, schema.Keys.Where(k => k is not ("pill.theme" or "pill.glass" or AddonHub.StyleKey or "island.positions")));
        sheet = new TaskbarEditSheet(this);
        outlines = new TaskbarOutlines(() => !values.Bool("pill.enabled") ? 0 : values.Int("pill.cornerRadius"), p => sheet.NameOf(p.Id, p.Name), id => TaskbarPiece.Of(View, schema, id) is not null);
        outlines.Pressed += p =>
        {
            if (Layout is not { } layout || link?.Press(layout, p) != true) return;
            if (p.Id is not ("page.previous" or "page.next")) Pick(p.Id, p.Name);
        };
        outlines.Removed += p =>
        {
            if (TaskbarPiece.Of(View, schema, p.Id) is { } piece && piece.Shown(values)) Turn(piece);
        };
        outlines.Moved += (part, place) => sheet.MoveTo(part.Id, place);
        card = new TaskbarEditCard(this, Key);
        seek.Tick += (_, _) => Ask();
        settle.Tick += (_, _) => KeepClear();
        foreach (Window w in Windows)
            w.Closing += (_, e) =>
            {
                if (over) return;
                e.Cancel = true; // Alt+F4 on one of them ends the editing, all of them
                w.Dispatcher.BeginInvoke(Close);
            };
    }

    private Window[] Windows => [outlines, card];

    // ── the taskbar ─────────────────────────────────────────────────────────────────────────────
    /// A settings change can replace the pill or its whole process. Reconnect on the original screen, not the one
    /// the pointer has moved to while using the card.
    private void Ask(IntPtr taskbar = default)
    {
        if (over) return;
        seek.Stop();
        link?.Dispose();
        link = null;
        if (taskbar == IntPtr.Zero) taskbar = TaskbarWindows.WindowOn(Addon, monitor);
        if (taskbar == IntPtr.Zero)
        {
            Lost(taken: false);
            return;
        }
        link = new TaskbarLink(taskbar);
        link.Told += Told;
        link.Lost += Lost;
        link.Show(View);
    }

    private void Told(TaskbarLayout now)
    {
        if (over || now.View != View) return;
        seeks = 0;
        // on another edge, or its monitor has another size or scale
        bool turned = Layout is { } was && (was.Edge != now.Edge || was.Scale != now.Scale || was.Length != now.Length);
        var app = Part == "app" ? Layout?.App(PartName) : null;
        Layout = now;
        if (!shown)
        {
            Start();
            return;
        }
        outlines.Show(now);
        if (Part == "app")
        {
            var current = now.App(PartName);
            if (app is null || current?.Arrival != app.Value.Arrival) PickNone();
            else if (current != app) Again();
        }
        if (!now.There) return;
        if (turned || !card.Placed) card.PlaceBy(now, Across(now));
        settle.Stop();
        settle.Start();
    }

    private void Start()
    {
        shown = true;
        EcoMode.Off();
        history.Begin();
        Theme.Changed += Restyle;
        UiStyle.Changed += Restyle;
        Theme.ScaleChanged += Rescale;
        AddonHub.Changed += StateChanged;
        Host.Apps.Changed += AppsChanged;
        outlines.Show();
        card.Show();
        outlines.Show(Layout!);
        Pick(Part, PartName);
        card.Activate();
    }

    /// The taskbar did not answer or went away: it is looked for again for a while, unless it never answered. `taken`:
    /// another Bloom is changing it now, which ends this.
    private void Lost(bool taken)
    {
        if (over) return;
        if (taken)
        {
            Close();
            return;
        }
        if (!shown || ++seeks > Seeks)
        {
            Close();
            Host.OpenSettings(SettingsView.AddonPageKey(Addon.Id));
            return;
        }
        outlines.Blank();
        Layout = null;
        settle.Stop();
        seek.Start();
    }

    /// The taskbar grew over the card or went to another end of its edge: the card moves, once nothing is held down.
    private void KeepClear()
    {
        if (Mouse.LeftButton == MouseButtonState.Pressed) return; // the timer looks again
        settle.Stop();
        if (Layout is { There: true } l && card.Astray(l)) card.PlaceBy(l, Across(l));
    }

    /// What the card lies across from: the whole taskbar along the top or bottom, so that it stays when another part is
    /// chosen; at a side, where a taskbar is much longer than the card, the part, when it is on it.
    private Int32Rect Across(TaskbarLayout l) =>
        (l.Upright ? l.Parts.Where(p => p.Id == Part && (PartName.Length == 0 || p.Name == PartName)).Select(p => (Int32Rect?)p.Rect).FirstOrDefault() : null) ?? l.Bounds;

    // ── what is being changed ───────────────────────────────────────────────────────────────────
    /// The part whose settings the card shows; "" for none.
    public void Pick(string id, string name = "")
    {
        Part = id;
        PartName = name;
        Folder.New = id == NewFolder;
        Folder.Confirm = null;
        Folder.Error = null;
        if (id is "folder") Folder.Selected = name;
        else if (id is "running") Folder.Selected = TaskbarEditor.Running;
        outlines.Choose(id, name);
        card.Fill(sheet.For(id, name), another: true);
        if (Layout is { } l && (l.Upright && id.Length > 0 || !card.Placed)) card.PlaceBy(l, Across(l));
        else card.Refit();
        if (shown) card.Activate();
    }

    internal bool CurrentApp(TaskbarPart app, int pid) => !over && View == TaskbarView.Bar && Layout is { } layout &&
        layout.App(app.Name) == app && link?.Press(layout, app, pid) == true;

    private void PickNone() => Pick("");

    /// Puts a piece on the taskbar or its island, and shows its settings; one that is there it takes off, and then none
    /// is chosen if it was. The whole taskbar's settings follow it: one of its finished looks is now another.
    public void Turn(TaskbarPiece piece)
    {
        bool on = !piece.Shown(Values);
        history.Change(piece.Key, () => piece.Show(Values, on), alone: true);
        card.Follow();
        if (on) Pick(piece.Part);
        else if (Part == piece.Part) PickNone();
        else if (Part == Whole) Again();
    }

    /// The taskbar or its island.
    public void Look(TaskbarView view)
    {
        if (view == View) return;
        View = view;
        outlines.Blank(); // what was there is not what can be pressed now
        link?.Show(view);
        card.Follow();
        Pick(view == TaskbarView.Island ? "island" : Whole); // the whole of it
        card.Loosen(); // until the add-on tells where that is
    }

    /// Runs a change of `what` that 되돌리기 takes back; `again`: the card's other lines follow it.
    public void Change(string what, Action change, bool again = false)
    {
        history.Change(what, change);
        card.Follow();
        if (again) Again();
    }

    /// A folder's change by a command, taken back by `undo`; null when nothing takes it back.
    public void Changed(Func<Task<CommandResult>>? undo)
    {
        if (over) return; // its answer came after 완료
        history.Changed(undo);
        card.Follow();
    }

    /// The settings a finished look changes, as they were without one.
    public void BackToFound(System.Collections.Generic.IEnumerable<string> keys) => history.BackToFound(keys);

    public async void Undo()
    {
        try
        {
            var r = await history.Undo();
            if (!r.Ok && !over && Part is not ("folder" or NewFolder))
            {
                string? why = Folder.Error;
                Pick("folder", Folder.Selected ?? ""); // the card that says why
                Folder.Error = why;
            }
        }
        catch (Exception e)
        {
            Log.Error("taskbar undo", e);
        }
        if (over) return;
        card.Follow();
        Again();
    }

    /// The card with the values as they are now, once the control that asked is done.
    public void Again() => card.Dispatcher.BeginInvoke(() =>
    {
        if (over) return;
        FollowFolder();
        if (TaskbarPiece.Of(View, Schema, Part) is { } piece && !piece.Shown(Values))
        {
            PickNone(); // it was taken off
            return;
        }
        card.Fill(sheet.For(Part, PartName), another: false);
        card.Refit();
    });

    /// The folder editor renamed, made or took apart the folder the card shows.
    private void FollowFolder()
    {
        if (Part is not ("folder" or "running" or NewFolder) || Folder.Busy || Folder.Error is not null) return;
        var state = Addon.State();
        if (Part == NewFolder)
        {
            if (Folder.New) return;
            if (Folder.Selected is { } made && state?.Items.ContainsKey(made) == true) (Part, PartName) = ("folder", made);
            else if (Folder.Selected is null or TaskbarEditor.Running) Part = ""; // 취소
        }
        else if (Part == "folder")
        {
            if (Folder.Selected is { } now && state?.Items.ContainsKey(now) == true) PartName = now;
            else if (Folder.Selected is null || state is not null && !state.Items.ContainsKey(PartName)) (Part, PartName) = ("", "");
        }
        outlines.Choose(Part, PartName);
    }

    private void AppsChanged() => card.Dispatcher.BeginInvoke(() =>
    {
        if (!over && Part == "app") Again();
    });

    /// The folders changed: their card follows, but not under a name being typed.
    private void StateChanged() => card.Dispatcher.BeginInvoke(() =>
    {
        if (!over && Part is "folder" or "running" or NewFolder or "app" && Keyboard.FocusedElement is not TextBox && !card.Busy) Again();
    });

    /// 세부 설정: ends the editing and opens the rest of the part's settings on their page.
    public void Fine(string part)
    {
        Close();
        Host.OpenTaskbarSettings(TaskbarMap.FoldOf(part));
    }

    /// A page of the settings, which the editing gives way to.
    public void Leave(string page)
    {
        Close();
        Host.OpenSettings(page);
    }

    // ── the windows ─────────────────────────────────────────────────────────────────────────────
    /// The keys of the whole editing, from the card.
    private bool Key(Key key, ModifierKeys mods)
    {
        if (Keyboard.FocusedElement is TextBox box)
            return box.Tag is Func<Key, bool> own && mods == ModifierKeys.None && own(key); // a field's own Enter and Esc
        // A folder's app buttons take Ctrl+Left/Right here as they do on the settings page.
        if (mods == ModifierKeys.Control && Keyboard.FocusedElement is InvokeBorder { Tag: Func<Key, bool> move } && move(key)) return true;
        if (card.ListKey(key)) return true;
        switch (key)
        {
            case System.Windows.Input.Key.Escape when mods == ModifierKeys.None:
                Close();
                return true;
            case System.Windows.Input.Key.Z when mods == ModifierKeys.Control:
                if (CanUndo) Undo();
                return true;
            default:
                return false;
        }
    }

    private void Restyle()
    {
        if (over) return;
        card.Restyle();
        Again();
        if (Layout is { } l) outlines.Show(l);
    }

    private void Rescale(double was, double now) => Restyle();

    /// Ends it: the taskbar is let go, and what was changed stays.
    public void Close()
    {
        if (over) return;
        over = true;
        if (open == this) open = null;
        seek.Stop();
        settle.Stop();
        link?.Dispose();
        Theme.Changed -= Restyle;
        UiStyle.Changed -= Restyle;
        Theme.ScaleChanged -= Rescale;
        AddonHub.Changed -= StateChanged;
        if (shown) Host.Apps.Changed -= AppsChanged;
        Values.Flush();
        Settings.Save();
        foreach (Window w in Windows) w.Close();
    }

    internal TaskbarEditCard CardForQa => card;

    internal TaskbarOutlines OutlinesForQa => outlines;
}
