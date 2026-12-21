using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.Ai;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// Settings by category (in SettingsWindow): the categories in `Nav` on the left, one page of grouped cards here.
/// ↑↓ move, Enter switches, ←→ for choices, Ctrl+Tab / Ctrl+PgDn for the next category.
/// A filter shows the matching lines of every category, headed by their category.
internal sealed partial class SettingsView : ScrollViewer
{
    private readonly Host host;
    private readonly StackPanel stack = new() { Margin = new Thickness(0, 0, 0, 24) };
    public readonly StackPanel Nav = new() { Margin = new Thickness(0, 2, 0, 12) };
    private readonly List<(Row row, Action? toggle, Func<int, bool>? step, string group, string title)> rows = new();
    private readonly List<Dropdown> dropdowns = new();
    /// The categories; `parent` names the one a sub-page sits under (an add-on's under 애드온), `mark` its dot in the list.
    private readonly List<(string key, string title, char glyph, string section, string? parent, System.Windows.Media.Brush? mark)> pages = new();
    private readonly Dictionary<string, int> hits = new();
    /// The open page's group titles as drawn, for the keys that jump to them (an add-on's page).
    private readonly List<(string title, FrameworkElement head)> heads = new();
    private readonly Dictionary<int, (OrderedRows list, string key)> orderKeys = new(); // row index → a line of an ordered list (Ctrl+↑↓ moves it)
    private int sel;
    private static string? drawing; // "AI로 전부 그리기" while it runs
    private string lastFilter = "";
    private bool redrawOwed; // something outside moved while a field was typed in or the mouse held (Follow)
    private bool rebuildQueued; // RebuildSoon's build is on its way
    private List<Ai.McpServerDef>? mcpFound; // 설정 > PC 작업 · MCP: the servers found on this PC, read once a visit
    private System.Threading.Tasks.Task<List<Ai.McpServerDef>>? mcpReading; // the read of mcpFound under way (ReadMcp)
    /// Where a page found a program on the PC (a CLI, a player), by what it asked for (Found): looked up once while the
    /// window stays in front, again when it comes back (Redraw), so one installed meanwhile shows.
    private readonly Dictionary<string, string?> programs = new();
    private IReadOnlyList<Native.MonitorNames.Screen>? screensNow; // the monitors, read once a build (Screens)

    /// Collect mode (SettingsCatalog): the lines the pages add are recorded here as text instead of built as rows.
    private List<SettingsCatalog.Line>? collected;

    /// The open category; kept for the next time the window opens.
    private static string current = "general";

    // where Build is: the sidebar section, the category and group the next lines go into
    private string section = "", pageKey = "", pageTitle = "", groupTitle = "";
    private bool pageShown;
    private StackPanel? card;

    /// Clears the window's filter line (a category picked while filtering).
    public Action? ClearFilter;

    /// Puts the keyboard back in the window's filter line (after a number field is done).
    public Action? FocusFilter;

    public SettingsView(Host host) : this(host, collectOnly: false)
    {
    }

    /// `collectOnly`: for Collect alone (SettingsCatalog), never shown: no scroll template, nothing followed.
    internal SettingsView(Host host, bool collectOnly)
    {
        this.host = host;
        if (collectOnly) return;
        Content = stack;
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Focusable = false;
        Template = Launcher.ThinScroll();
        // a field left, or a slider or the scroll bar let go: what moved meanwhile shows now
        LostKeyboardFocus += (_, _) => PayRedraw();
        LostMouseCapture += (_, _) => PayRedraw();
        // 업데이트 확인's line and the AI accounts' sign-in lines follow while the window is open
        Loaded += (_, _) =>
        {
            Updates.Changed += OnUpdates;
            UsageLogin.Changed += OnUpdates;
            GptCatalog.Updated += OnCatalog;
            ClaudeCatalog.Updated += OnCatalog;
            ApiCatalog.Updated += OnCatalog;
            OmpCatalog.Updated += OnCatalog;
            Addons.AddonHub.Changed += OnAddons;
            EmbeddedEverything.Changed += OnEverything;
        };
        Unloaded += (_, _) =>
        {
            Updates.Changed -= OnUpdates;
            UsageLogin.Changed -= OnUpdates;
            GptCatalog.Updated -= OnCatalog;
            ClaudeCatalog.Updated -= OnCatalog;
            ApiCatalog.Updated -= OnCatalog;
            OmpCatalog.Updated -= OnCatalog;
            Addons.AddonHub.Changed -= OnAddons;
            EmbeddedEverything.Changed -= OnEverything;
            foreach (var dd in dropdowns) dd.Close();
        };
    }

    private void OnUpdates() => Follow(() => true, false);

    /// A model list came in: the pages that offer its models.
    private void OnCatalog() => Follow(() => current is "ai" or "accounts" || lastFilter.Length > 0, false);

    /// An add-on's status moved (the host started, the symbol files came in, the taskbar's folders changed): its page
    /// follows where it is scrolled to.
    private void OnAddons() => Follow(() => current is "addons" or "notices" || current.StartsWith("addon:", StringComparison.Ordinal) || lastFilter.Length > 0, true);

    /// The window came back to the front: whatever moved meanwhile, where the page is scrolled to, held back like the
    /// rest under a field being typed in; the programs found are looked for again.
    internal void Redraw()
    {
        programs.Clear();
        Follow(() => true, true);
    }

    /// A program a page looks for on the PC (`key` names it and what was asked), from the last look while the window
    /// stays in front (Redraw drops them).
    private string? Found(string key, Func<string?> find)
    {
        if (!programs.TryGetValue(key, out string? path)) programs[key] = path = find();
        return path;
    }

    /// The monitors connected now, read once a build however many lines show them.
    private IReadOnlyList<Native.MonitorNames.Screen> Screens() => screensNow ??= Native.MonitorNames.Read();

    /// Something outside moved what a page shows: the page follows while `shows` (built again where it is scrolled to
    /// when `inPlace`), but not under a field being typed in or the mouse held (the redraw would drop the text or the
    /// drag); then it is owed, and comes once they are let go (PayRedraw).
    private void Follow(Func<bool> shows, bool inPlace)
    {
        if (Dispatcher.HasShutdownStarted) return;
        Dispatcher.BeginInvoke(() =>
        {
            if (!IsLoaded || !IsVisible || !shows()) return;
            if (InUse())
            {
                redrawOwed = true;
                return;
            }
            if (inPlace) RebuildInPlace();
            else Build(lastFilter);
        }, System.Windows.Threading.DispatcherPriority.Background);
    }

    /// A field left or the mouse let go: the redraw held back meanwhile, where the page is scrolled to.
    private void PayRedraw()
    {
        if (!redrawOwed) return;
        redrawOwed = false;
        Follow(() => true, true);
    }

    /// A field on the page has the keyboard (or kept it as the window's focus while another window is in front, so
    /// the text typed so far comes back with the window), or the mouse is held on the page (a slider, the scroll bar).
    private bool InUse()
    {
        foreach (var focused in new[] { Keyboard.FocusedElement, FocusManager.GetFocusedElement(FocusManager.GetFocusScope(this)) })
            if (focused is TextBox box && IsAncestorOf(box)) return true;
        return Mouse.Captured is DependencyObject held && (held == this || IsAncestorOf(held));
    }

    /// Builds again once the handlers running now are done (a value other lines follow); asks before then make one build.
    private void RebuildSoon()
    {
        if (rebuildQueued) return;
        rebuildQueued = true;
        Dispatcher.BeginInvoke(() =>
        {
            rebuildQueued = false;
            Build(lastFilter);
        });
    }

    /// Builds again where the page is scrolled to (a fold, a folder picked, an add-on's state changing).
    private void RebuildInPlace()
    {
        double y = VerticalOffset;
        Build(lastFilter);
        ScrollToVerticalOffset(y);
    }

    /// A line: its title, a faint line under it, its control at the end, and no icon (the sidebar carries the page's).
    /// Its height grows with a second line under it. `folded`: a match from under a 자세히 fold, marked so after its title.
    /// `below`: a row of keys under the title and its line, inside the line, so its highlight takes them in too.
    /// `lead`: a small picture before the title (what a switch turns on, AddonPictures.Tile). `picked`: what is picked now,
    /// after the title in the accent ("자리 · 오른쪽 아래").
    private static Row Line(string title, string? sub, FrameworkElement? control, bool folded = false, FrameworkElement? below = null, FrameworkElement? lead = null,
        string? picked = null)
    {
        var r = new Row(null) { Height = double.NaN, MinHeight = 56, Margin = new Thickness(0), Padding = new Thickness(0, 9, 12, 9), Selectable = false };
        if (lead is not null)
        {
            lead.Margin = new Thickness(0, 0, 14, 0);
            r.Add(lead, GridLength.Auto);
        }
        FrameworkElement Title()
        {
            var t = Theme.T(picked is null ? title : title + " · ", 13, Theme.P.Text, Theme.Medium);
            if (!folded && picked is null) return t;
            var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            line.Children.Add(t);
            if (picked is not null) line.Children.Add(Theme.T(picked, 13, Theme.P.AccentText, Theme.Medium));
            if (!folded) return line;
            var more = Theme.T(Tr("자세히", "Details"), 11, Theme.P.TextFaint);
            more.Margin = new Thickness(8, 1, 0, 0);
            more.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(more);
            return line;
        }
        if (sub is null && below is null)
        {
            r.Add(folded || picked is not null ? Title() : Theme.Label(title, 13, Theme.P.Text, Theme.Medium, true), new GridLength(1, GridUnitType.Star));
        }
        else
        {
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(Title());
            if (sub is not null)
            {
                // up to two lines next to a wide control (a long line was cut at one), Korean words kept whole
                var s = Theme.T(Hangul.KeepAll(sub), 12, Theme.P.TextFaint);
                s.TextWrapping = TextWrapping.Wrap;
                s.MaxHeight = Math.Ceiling(s.FontSize * s.FontFamily.LineSpacing * 2) + 1;
                s.Margin = new Thickness(0, 2, 0, 0);
                s.ToolTip = sub.Length > 40 ? sub : null;
                text.Children.Add(s);
            }
            if (below is not null) text.Children.Add(below);
            r.Add(text, new GridLength(1, GridUnitType.Star));
        }
        if (control is not null)
        {
            control.Margin = new Thickness(16, 0, 0, 0);
            r.Add(control, GridLength.Auto);
        }
        return r;
    }

    /// A category: a title and one line under it on its page, an entry in the list on the left. A sub-page (`parent`)
    /// shows the way back (애드온 › 작업표시줄) in place of its title, and sits indented under its parent in the list.
    /// False: none of its lines show (another category is open, no filter, not collecting), so the caller adds none.
    private bool Page(string key, string title, char glyph, string blurb, string filter, string? parent = null, System.Windows.Media.Brush? mark = null)
    {
        pages.Add((key, title, glyph, section, parent, mark));
        pageKey = key;
        pageTitle = title;
        groupTitle = "";
        card = null;
        dimming = false;
        pageShown = false;
        groupShown = false;
        if (collected is null && filter.Length == 0 && key == current)
        {
            if (parent is not null) stack.Children.Add(Crumb(parent, title));
            else
            {
                var t = Theme.T(title, 15, Theme.P.Text, Theme.Semi);
                t.Margin = new Thickness(32, 24, 32, 0);
                stack.Children.Add(t);
            }
            if (blurb.Length > 0)
            {
                var b = Theme.T(Hangul.KeepAll(blurb), 13, Theme.P.TextDim, Theme.Regular, false);
                b.TextWrapping = TextWrapping.Wrap;
                b.MaxWidth = 600; // a readable measure on a wide window
                b.HorizontalAlignment = HorizontalAlignment.Left;
                b.Margin = new Thickness(32, 4, 32, 0);
                stack.Children.Add(b);
            }
            pageShown = true;
        }
        return collected is not null || filter.Length > 0 || key == current;
    }

    /// ← 애드온 › 작업표시줄: a sub-page's top line; the arrow and the parent's name open the parent.
    private FrameworkElement Crumb(string parent, string title)
    {
        string up = pages.FirstOrDefault(p => p.key == parent).title ?? parent;
        var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(32, 20, 32, 0) };
        var arrow = Theme.Glyph(G.Back, 11, Theme.P.TextDim);
        arrow.HorizontalAlignment = HorizontalAlignment.Center;
        arrow.VerticalAlignment = VerticalAlignment.Center;
        var back = new SmoothBorder
        {
            Width = 26,
            Height = 26,
            CornerRadius = Radii.Control(7, 26),
            Background = Theme.P.Key,
            Cursor = Cursors.Hand,
            ToolTip = up,
            Child = arrow,
        };
        var name = Theme.T(up, 13, Theme.P.TextDim);
        name.Cursor = Cursors.Hand;
        name.Margin = new Thickness(10, 0, 0, 0);
        name.VerticalAlignment = VerticalAlignment.Center;
        foreach (var e in new FrameworkElement[] { back, name })
            e.MouseLeftButtonUp += (_, a) =>
            {
                Go(parent);
                a.Handled = true;
            };
        var chevron = Theme.Glyph(G.Right, 9, Theme.P.TextFaint);
        chevron.Margin = new Thickness(8, 1, 8, 0);
        chevron.VerticalAlignment = VerticalAlignment.Center;
        var t = Theme.T(title, 13, Theme.P.Text, Theme.Semi);
        t.VerticalAlignment = VerticalAlignment.Center;
        line.Children.Add(back);
        line.Children.Add(name);
        line.Children.Add(chevron);
        line.Children.Add(t);
        return line;
    }

    private bool groupShown; // the page has a group on it already (the first sits closer to the page's title)
    private string? groupNote; // a line under the group's title
    private (string text, Action click)? groupButton; // a text button at the end of the group's title

    /// A group of lines inside the category: a small title over one card; `note` a line under the title, `button` a
    /// text button beside it (미리 보기, 목록 다시 읽기).
    private void Header(string title, string? note = null, (string text, Action click)? button = null)
    {
        groupTitle = title;
        groupNote = note;
        groupButton = button;
        card = null;
        dimming = false;
    }

    /// The card the next line goes into (made on the first line, so empty groups leave nothing).
    private StackPanel Card(string filter)
    {
        if (card is not null) return card;
        if (filter.Length > 0 && !pageShown)
        {
            var t = Theme.T(pageTitle, 15, Theme.P.Text, Theme.Semi);
            t.Margin = new Thickness(32, stack.Children.Count == 0 ? 22 : 26, 28, 0);
            stack.Children.Add(t);
            pageShown = true;
        }
        double top = groupShown ? 28 : 20;
        groupShown = true;
        if (groupTitle.Length > 0)
        {
            var g = Theme.T(groupTitle, 13, Theme.P.Text, Theme.Semi);
            g.VerticalAlignment = VerticalAlignment.Center;
            var head = new DockPanel { Margin = new Thickness(32, top, 32, groupNote is null ? 10 : 2), LastChildFill = true };
            if (groupButton is { } button)
            {
                var b = ToolUi.TextButton(button.text, button.click);
                b.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(b, Dock.Right);
                head.Children.Add(b);
            }
            head.Children.Add(g);
            stack.Children.Add(head);
            if (filter.Length == 0) heads.Add((groupTitle, head));
            if (groupNote is not null)
            {
                var n = Theme.T(Hangul.KeepAll(groupNote), 12, Theme.P.TextFaint);
                n.TextWrapping = TextWrapping.Wrap;
                n.Margin = new Thickness(32, 0, 32, 10);
                stack.Children.Add(n);
            }
        }
        // a faint card with no outline; its lines inset by its padding so a chosen line's fill keeps clear of its corners
        card = new StackPanel();
        stack.Children.Add(new SmoothBorder
        {
            Background = UiStyle.Dew ? DewTones.Now.Card : Theme.P.Card,
            TopLine = UiStyle.Dew ? DewTones.Now.CardTop : null, // 이슬: raised, a light along its top and no outline
            CornerRadius = Radii.Card(12),
            Padding = new Thickness(4),
            Margin = new Thickness(32, groupTitle.Length > 0 ? 0 : top, 32, 0),
            Child = card,
        });
        return card;
    }

    /// A line (when it shows: the open category, or a match while filtering) → its row, else null.
    /// A line with an action but no control of its own (계정 추가…, 둘러보기, 업데이트 기록) ends in a › and takes the hand
    /// cursor, as an add-on's line does, so it reads as something to press and not as a fact.
    private Row? Add(string title, string? sub, FrameworkElement? control, Action? toggle, Func<int, bool>? step, string filter)
    {
        bool action = control is null && toggle is not null;
        return Place(title, sub, () =>
        {
            if (action)
            {
                control = Theme.Glyph(G.Right, 10, Theme.P.TextFaint);
                control.VerticalAlignment = VerticalAlignment.Center;
            }
            var row = Line(title, sub, control, folding && filter.Length > 0);
            if (action) row.Cursor = Cursors.Hand;
            return row;
        }, toggle, step, filter);
    }

    // ── 자세히 · N개 ──
    /// The folds open now (page/fold), kept while this window is open; a new window starts with all of them folded.
    private readonly HashSet<string> unfolded = new();
    private bool folding; // the lines being added are a fold's
    private bool indenting; // the lines being added belong to the line above them (shown while it is on): set in by 20
    private string? nextTip; // a tooltip for the next line (Tip)

    /// The defaults a fold compares the values with (바꾼 값 N개).
    private static readonly Settings Defaults = new();

    /// A tooltip on the next line placed (its numbers, what the line under it leaves out).
    private void Tip(string text) => nextTip = text;

    /// 자세히 · N개: the rarely changed lines of a card, folded under a last line that opens and closes them; folded, it
    /// counts the ones whose value is not the default. Filtering and collecting ignore the fold (every line is found, and
    /// a match is marked 자세히). `lines`: whether the value is changed, and what adds the line.
    private void More(string id, string filter, List<(bool changed, Action add)> lines)
    {
        if (lines.Count == 0) return;
        bool all = collected is not null || filter.Length > 0;
        string key = pageKey + "/" + id;
        bool open = all || unfolded.Contains(key);
        if (!all)
        {
            int changed = lines.Count(l => l.changed);
            Disclose(Tr($"자세히 · {lines.Count}개", $"Details · {lines.Count}"), !open && changed > 0 ? Tr($"바꾼 값 {changed}개", $"{changed} modified") : null, open, () =>
            {
                if (!unfolded.Remove(key)) unfolded.Add(key);
                RebuildInPlace();
            }, filter);
        }
        if (!open) return;
        folding = true;
        foreach (var (_, add) in lines) add();
        folding = false;
    }

    /// A feature switched off on 기능 takes its lines elsewhere with it: one line in their place says so, and Enter opens
    /// 기능. Off only when every one of `keys` is off. True: the caller adds nothing more for it.
    private bool FeatureOff(string filter, params string[] keys)
    {
        if (keys.Any(Features.On)) return false;
        string names = string.Join(", ", keys.Select(k => Features.All.First(f => f.key == k).name));
        Add(names, Tr("꺼진 기능 · 기능에서 켜기", "Feature disabled · Enable in Features"), null, () => Go("features"), null, filter);
        return true;
    }

    /// The lines after a feature's switch (FeatureGate) while it is off, until the group or the page ends (Header, Page)
    /// or EndGate.
    private bool dimming;

    /// How faint an off feature's lines are.
    private const double DimmedOpacity = 0.4;

    /// The open page's feature switches (FeatureGate), by feature: the row the 기능 page's › selects.
    private readonly Dictionary<string, int> featureRows = new();

    /// A feature's own lines start here (FeatureHomes names where): the switch the 기능 page has for it, the same setting,
    /// and the lines after it dimmed and still while it is off (EndGate, the next group or page ends that). `also`: other
    /// features the lines serve too (번역 serves Bloom Lens as well), kept lit while any of them is on. The launcher's
    /// search lists the switch on 기능 alone.
    private void FeatureGate(string filter, string key, params string[] also)
    {
        System.Diagnostics.Debug.Assert(FeatureHomes.Page.ContainsKey(key), "a feature's lines are where FeatureHomes says");
        if (collected is null)
        {
            var f = Features.All.First(x => x.key == key);
            if (SwitchRow(f.name, f.about, Features.On(key), v => SetFeature(key, v), filter) is not null) featureRows[key] = rows.Count - 1;
        }
        dimming = !Features.On(key) && !also.Any(Features.On);
    }

    /// The lines after a feature's (FeatureGate) are done, in the middle of a group.
    private void EndGate() => dimming = false;

    /// A feature on or off, from 기능 or from its switch where its lines are: its shortcuts follow, and the page is drawn
    /// again where it is scrolled to (its lines light or dim, its other switch follows while filtering).
    private void SetFeature(string key, bool on)
    {
        Features.Set(key, on);
        host.ApplyHotkeys();
        if (key == "docs") FileAssoc.Repair(); // Explorer's 연결 프로그램 follows the switch
        if (key == "board") host.SyncBoardMcp(); // the board MCP listens only while 보드 is on
        Dispatcher.BeginInvoke(RebuildInPlace);
    }

    /// 기능's line of a feature with lines elsewhere (FeatureHomes), as an add-on's line is: its switch, which takes its
    /// own click, and a ›; the rest of the line and Enter open those lines (GoFeature), ←→ switch it.
    private void FeatureLine(string title, string about, string key, string filter)
    {
        if (SkipControl(title, about, filter)) return;
        var sw = Toggle(Features.On(key), v => SetFeature(key, v), out var flip);
        sw.Cursor = Cursors.Hand;
        sw.MouseLeftButtonUp += (_, e) =>
        {
            flip();
            e.Handled = true;
        };
        var end = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        end.Children.Add(sw);
        var chevron = Theme.Glyph(G.Right, 10, Theme.P.TextFaint);
        chevron.Margin = new Thickness(14, 0, 0, 0);
        chevron.VerticalAlignment = VerticalAlignment.Center;
        end.Children.Add(chevron);
        if (Add(title, about, end, () => GoFeature(key), d =>
            {
                if (sw.On != d > 0) flip();
                return true;
            }, filter) is { } row)
            row.Cursor = Cursors.Hand;
    }

    /// The 기능 page's › : the page with the feature's lines, its switch selected and scrolled to.
    private void GoFeature(string key)
    {
        Go(FeatureHomes.Page[key]);
        Dispatcher.BeginInvoke(() =>
        {
            if (featureRows.TryGetValue(key, out int at)) Select(at);
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    /// A line and a row of keys under it (사용할 대화), each on or off on its own; while filtering or collecting, the line
    /// under the title names the keys too, so a key's name finds it.
    private void KeyChips(string title, string sub, List<(string label, bool on, Action<bool> set)> chips, string filter)
    {
        string names = string.Join(", ", chips.Select(c => c.label));
        string shown = collected is null && filter.Length == 0 ? sub : $"{sub} · {names}";
        Place(title, shown, () => Line(title, shown, null, folding && filter.Length > 0, Chips(chips)), null, null, filter);
    }

    /// 자세히 · N개: a card's last line, opening the lines folded under it (`flip`): a chevron (turned down when open), the
    /// words, and `note` after them (a summary of the folded values, or what the open lines are).
    private void Disclose(string title, string? note, bool open, Action flip, string filter) =>
        Place(title, note, () =>
        {
            var r = new Row(null) { Height = double.NaN, MinHeight = 44, Margin = new Thickness(0), Padding = new Thickness(0, 6, 12, 6), Selectable = false, Cursor = Cursors.Hand };
            var chevron = Theme.Glyph(open ? G.Down : G.Right, 10, Theme.P.TextDim);
            chevron.Margin = new Thickness(0, 1, 6, 0);
            r.Add(chevron, GridLength.Auto);
            r.Add(Theme.Label(title, 12, Theme.P.TextDim, Theme.Medium), GridLength.Auto);
            var n = Theme.T(note ?? "", 12, Theme.P.TextFaint);
            n.Margin = new Thickness(12, 0, 0, 0);
            n.ToolTip = note is { Length: > 60 } ? note : null;
            r.Add(n, new GridLength(1, GridUnitType.Star));
            return r;
        }, flip, null, filter);

    /// A line made by `make`, placed like Add's: recorded while collecting, matched while filtering, then into the card.
    private Row? Place(string title, string? sub, Func<Row> make, Action? toggle, Func<int, bool>? step, string filter)
    {
        string? tip = nextTip;
        nextTip = null;
        if (collected is not null)
        {
            collected.Add(new SettingsCatalog.Line(title, sub ?? "", groupTitle, pageKey, pageTitle));
            return null;
        }
        if (filter.Length > 0)
        {
            if (!Matches(title, sub, filter)) return null;
            hits[pageKey] = hits.GetValueOrDefault(pageKey) + 1;
        }
        else if (pageKey != current) return null;
        var r = make();
        if (tip is not null) r.ToolTip = tip;
        if (indenting && filter.Length == 0) r.Margin = new Thickness(20, 0, 0, 0);
        if (dimming)
        {
            // an off feature's line (FeatureGate): shown for what it holds, but it takes no click, key or arrow
            r.Opacity = DimmedOpacity;
            r.IsEnabled = false;
            toggle = null;
            step = null;
        }
        int index = rows.Count;
        r.Clicked = () =>
        {
            Select(index);
            toggle?.Invoke();
        };
        // the keyboard moving into the line (a Tab stop inside it) selects it, so Enter and the arrows act on the line the keyboard is in
        r.GotKeyboardFocus += (_, _) => Select(index, false);
        rows.Add((r, toggle, step, groupTitle, title));
        var into = Card(filter);
        if (into.Children.Count > 0) into.Children.Add(new SmoothBorder { Height = 1, Background = Theme.P.Rule });
        into.Children.Add(r);
        return r;
    }

    private Query? filterQuery;

    private bool Matches(string title, string? sub, string filter)
    {
        if (filterQuery?.Raw != filter) filterQuery = new Query(filter);
        return Matcher.Score(filterQuery, new MatchTarget(title, new[] { sub ?? "", groupTitle, pageTitle })) > 0;
    }

    /// A filter visits every page. Skip building controls for lines Place would discard; consume their tips too.
    private bool SkipControl(string title, string? sub, string filter)
    {
        if (Record(title, sub, filter)) return true;
        if (filter.Length == 0 || Matches(title, sub, filter)) return false;
        nextTip = null;
        return true;
    }

    /// Collect mode: records the line and tells the helper not to build its control (the helpers that end in Add).
    private bool Record(string title, string? sub, string filter)
    {
        if (collected is null) return false;
        Add(title, sub, null, null, null, filter);
        return true;
    }

    private static Switch Toggle(bool value, Action<bool> set, out Action toggle)
    {
        var sw = new Switch(value);
        toggle = () =>
        {
            sw.On = !sw.On;
            set(sw.On);
            Settings.Save();
        };
        return sw;
    }

    /// A switch at the end of its line: click or Enter flips it, and the value is saved (Toggle).
    private Row? SwitchRow(string title, string? sub, bool value, Action<bool> set, string filter)
    {
        if (SkipControl(title, sub, filter)) return null;
        var sw = Toggle(value, set, out var toggle);
        return Add(title, sub, sw, toggle, null, filter);
    }

    /// A segmented choice: click or ←→ picks, Enter goes round. Past `most` options (four), a list that opens under the value
    /// (Menu).
    private void Choice(string title, string? sub, (string value, string label)[] options, string value, Action<string> set, string filter, int most = 4)
    {
        if (options.Length > most)
        {
            Menu(title, sub, options.Select(o => (o.value, o.label, (string?)null)).ToArray(), value, set, filter);
            return;
        }
        if (SkipControl(title, sub, filter)) return;
        var seg = new Segmented(options, value);
        void Pick(string v)
        {
            set(v);
            Settings.Save();
        }
        seg.Picked += Pick;
        Add(title, sub, seg, () => Pick(seg.Cycle()), d =>
        {
            Pick(seg.Step(d));
            return true;
        }, filter);
    }

    /// A choice of how something looks: its options as pictures under the line's title (PictureChoice); click or ←→
    /// picks, Enter goes round.
    /// `above`: a line of its own between the title and the pictures (정리 세기's squares).
    private void Pictures(string title, string? sub, (string value, string label, Func<bool, FrameworkElement> picture)[] options, string value, Action<string> set, string filter, FrameworkElement? above = null)
    {
        if (SkipControl(title, sub, filter)) return;
        var pc = new PictureChoice(options, value);
        FrameworkElement below = pc;
        if (above is not null)
        {
            var both = new StackPanel();
            both.Children.Add(above);
            both.Children.Add(pc);
            below = both;
        }
        void Pick(string v)
        {
            set(v);
            Settings.Save();
        }
        pc.Picked += Pick;
        Place(title, sub, () => Line(title, sub, null, folding && filter.Length > 0, below), () => Pick(pc.Cycle()), d =>
        {
            Pick(pc.Step(d));
            return true;
        }, filter);
    }

    /// A switch whose line starts with a picture of what it turns on (AddonPictures.Thumb), the picture lit while on;
    /// without one (an add-on that ships none), a plain switch.
    private void PictureSwitch(string title, string? sub, Func<bool, FrameworkElement>? picture, bool value, Action<bool> set, string filter)
    {
        if (SkipControl(title, sub, filter)) return;
        var sw = Toggle(value, set, out var t);
        Place(title, sub, () => Line(title, sub, sw, folding && filter.Length > 0, null, picture is null ? null : AddonPictures.Tile(picture, value)), t, null, filter);
    }

    /// A value along a track (LevelSlider): dragging sets it as it moves, letting go saves it; ←→ step it by `step`.
    /// `kept`: after the value is let go (or stepped), what follows it (a preview drawn again). `mark`: a reading shown on
    /// the track (LevelSlider.Mark), -1 for none.
    private void Level(string title, string? sub, int value, int min, int max, int step, Func<int, string> label, Action<int> set, string filter, Action? kept = null, int mark = -1)
    {
        if (SkipControl(title, sub, filter)) return;
        var slider = new LevelSlider(value, min, max, label);
        if (mark >= 0) slider.Mark(mark);
        slider.Moved += set;
        slider.Picked += _ =>
        {
            Settings.Save();
            kept?.Invoke();
        };
        Add(title, sub, slider, null, d =>
        {
            set(slider.Step(d * step));
            Settings.Save();
            kept?.Invoke();
            return true;
        }, filter);
    }

    /// A global shortcut, pressed in (KeyRecorder): the row's Enter or a click listens for it; the line under it says
    /// whether Windows gave it to us. A line with no key says what the key would do, like one with a key; its 지정 says the
    /// rest (KeyRecorder).
    private void Shortcut(string name, string title, string what, string value, Action<string> set, string filter)
    {
        string sub = host.Shortcuts?.Status(name) switch
        {
            "taken" => Tr("다른 앱이 이미 쓰고 있습니다 — 다른 조합을 누르세요", "Already in use by another app — press a different combination"),
            _ => what, // "ok", none set, or set but not registered (its feature is off)
        };
        if (SkipControl(title, sub, filter)) return;
        var keys = new KeyRecorder(value)
        {
            Listening = on => host.Shortcuts?.Pause(on),
            Done = () => FocusFilter?.Invoke(),
            Check = combo => host.Shortcuts?.Owner(combo) is { } owner && owner != name ? Tr("Bloom에서 사용 중인 키", "Shortcut already used by Bloom") : null,
        };
        keys.Picked += v =>
        {
            set(v);
            Settings.Save();
            host.ApplyHotkeys();
            RebuildSoon(); // the status line under it
        };
        Add(title, sub, keys, keys.Start, null, filter);
    }

    /// A length of time on its row (보관 기간, 쉬는 대화 닫기): DurationField, the row's Enter (or a click) puts the caret
    /// in it; the line under it (`sub` of the value) follows a change.
    private void Duration(string title, Func<int, string?> sub, int value, int max, (string key, string label, int minutes)[] units, Action<int> set, string filter)
    {
        if (SkipControl(title, sub(value), filter)) return;
        var field = new DurationField(value, max, units) { Done = () => FocusFilter?.Invoke() };
        field.Changed += v =>
        {
            set(v);
            Settings.Save();
            RebuildSoon();
        };
        Add(title, sub(value), field, field.FocusBox, null, filter);
    }

    /// A line of text on its row (a model name, a program's path): TextField; empty = the default.
    private void Field(string title, string? sub, string? value, string hint, Action<string> set, string filter, Func<string, string?>? check = null)
    {
        if (SkipControl(title, sub, filter)) return;
        var field = new TextField(value, hint) { Done = () => FocusFilter?.Invoke(), Check = check };
        field.Applied += v =>
        {
            set(v);
            Settings.Save();
            RebuildSoon();
        };
        Add(title, sub, field, field.FocusBox, null, filter);
    }

    /// A choice from a list that opens under the value (many options): click or Enter opens it, ←→ step.
    private void Menu(string title, string? sub, (string value, string label, string? sub)[] options, string value, Action<string> set, string filter)
    {
        if (SkipControl(title, sub, filter)) return;
        var dd = new Dropdown(options, value);
        void Pick(string v)
        {
            set(v);
            Settings.Save();
        }
        dd.Picked += Pick;
        dropdowns.Add(dd);
        Add(title, sub, dd, dd.Open, d =>
        {
            Pick(dd.Step(d));
            return true;
        }, filter);
    }

    public void Build(string filter)
    {
        filter = filter.Trim();
        int keep = filter == lastFilter ? sel : 0;
        lastFilter = filter;
        redrawOwed = false; // this build shows what moved
        screensNow = null;
        foreach (var dd in dropdowns) dd.Close();
        dropdowns.Clear();
        stack.Children.Clear();
        rows.Clear();
        orderKeys.Clear();
        featureRows.Clear();
        leadPage = filter.Length > 0 ? LeadPage(filter) : null; // the page names as the last build listed them
        pages.Clear();
        hits.Clear();
        heads.Clear();
        AccentRowForQa = -1; // set again only while 일반 shows the colour picker
        BuildPages(Settings.Current, filter);
        leadPage = null;
        if (filter.Length == 0 && current.StartsWith("addon:", StringComparison.Ordinal) && !pages.Any(p => p.key == current))
        {
            current = "addons"; // an add-on gone since (one taken out of user-addons)
            Build(filter);
            return;
        }

        if (filter.Length > 0 && rows.Count == 0)
        {
            var none = Theme.T(Tr("검색된 설정 없음", "No matching settings"), 13, Theme.P.TextFaint);
            none.Margin = new Thickness(32, 26, 28, 0);
            stack.Children.Add(none);
        }
        BuildNav(filter);
        if (keep == 0) ScrollToTop();
        Select(Math.Min(keep, rows.Count - 1));
    }

    /// While a filter is typed: the category whose own name it matches best, whose matches come first (단축키 finds the
    /// 단축키 page before the 기능 lines that mention a shortcut). Null: the filter names no category.
    private string? leadPage;

    /// The top-level category the filter matches by name, scored the way the lines are (Matcher), from the categories
    /// the last build listed.
    private string? LeadPage(string filter)
    {
        var q = new Query(filter);
        string? best = null;
        int top = 0;
        foreach (var p in pages)
        {
            if (p.parent is not null) continue;
            int score = Matcher.Score(q, new MatchTarget(p.title, Array.Empty<string>()));
            if (score > top)
            {
                top = score;
                best = p.key;
            }
        }
        return best;
    }

    /// Every category in the sidebar's three sections, 데이터 and 정보 on their own at the end (one source of the lines,
    /// for Build and Collect). The lead page (leadPage) is built first, so its matches head the list; the sidebar keeps
    /// this order.
    private void BuildPages(Settings s, string filter)
    {
        string basic = Tr("기본", "Default"), tools = Tr("도구와 애드온", "Tools & Add-ons");
        var steps = new (string section, string key, Action<Settings, string> build)[]
        {
            (basic, "general", PageGeneral), (basic, "launcher", PageLauncher), (basic, "features", PageFeatures), (basic, "shortcuts", PageShortcuts),
            ("AI", "ai", PageAi), ("AI", "accounts", PageAccounts), ("AI", "mcp", PageMcp), ("AI", "notices", PageNotices),
            (tools, "tools", PageTools), (tools, "addons", PageAddons),
            ("", "data", PageData), ("", "about", PageAbout),
        };
        if (leadPage is null)
        {
            foreach (var (sec, _, build) in steps)
            {
                section = sec;
                build(s, filter);
            }
            return;
        }
        // the lead first, then the list put back in its order (a step's sub-pages stay under it)
        var step = new Dictionary<string, int>();
        foreach (int i in Enumerable.Range(0, steps.Length).OrderBy(i => steps[i].key == leadPage ? 0 : 1))
        {
            int from = pages.Count;
            section = steps[i].section;
            steps[i].build(s, filter);
            for (int p = from; p < pages.Count; p++) step[pages[p].key] = i;
        }
        var ordered = pages.OrderBy(p => step[p.key]).ToList();
        pages.Clear();
        pages.AddRange(ordered);
    }

    /// The page a key of an older layout went to (a search line, a notice or a QA list may still name one).
    internal static string PageOf(string key) => key switch
    {
        "performance" => "general",
        "home" or "search" => "launcher",
        "clipboard" or "screen" or "lens" or "player" => "tools",
        "taskbar" => AddonPageKey(Addons.AddonProtocol.Id),
        _ => key,
    };

    /// An add-on's own page under 애드온.
    internal static string AddonPageKey(string id) => "addon:" + id;

    /// Every line of every category as text, for the launcher's settings search (SettingsCatalog). Nothing is built;
    /// the pages skip what reads the disk or the PC (MCP servers, Lens files, CLIs) while this runs.
    public List<SettingsCatalog.Line> Collect() => Collect(BuildPages);

    /// The tests: 설정 > 애드온's lines alone (the other pages want a started Host), for `taskbar` (a hand-made one) or the
    /// shipped one, and `listed` and `users` (hand-made ones, none by default) in place of the catalog's and the user's.
    internal List<SettingsCatalog.Line> CollectAddonsForTests(Addons.Addon? taskbar = null, IReadOnlyList<Addons.Addon>? users = null,
        IReadOnlyList<Addons.Addon>? listed = null)
    {
        taskbarAddon = taskbar;
        listedAddons = listed ?? Array.Empty<Addons.Addon>();
        userAddons = users ?? Array.Empty<Addons.Addon>();
        return Collect(PageAddons);
    }

    private List<SettingsCatalog.Line> Collect(Action<Settings, string> build)
    {
        collected = new();
        screensNow = null;
        build(Settings.Current, "");
        return collected;
    }

    /// The categories on the left under their section names (a hairline before the one with none): the open one on a
    /// fill in the plain text colour; while filtering, how many lines each has.
    private void BuildNav(string filter)
    {
        Nav.Children.Clear();
        string? last = null;
        foreach (var (key, title, glyph, sec, parent, mark) in pages)
        {
            if (parent is not null)
            {
                Nav.Children.Add(SubNav(key, title, mark, filter));
                continue;
            }
            if (sec != last)
            {
                if (UiStyle.Dew) Nav.Children.Add(DewSection(sec, last is null));
                else if (sec.Length == 0) Nav.Children.Add(new SmoothBorder { Height = 1, Background = Theme.P.Line, Margin = new Thickness(20, 8, 20, 8) });
                else
                {
                    var head = Theme.T(sec, 12, Theme.P.TextFaint, Theme.Regular, false);
                    head.Margin = new Thickness(20, last is null ? 4 : 12, 12, 4);
                    Nav.Children.Add(head);
                }
                last = sec;
            }
            bool on = filter.Length == 0 && key == current;
            int count = hits.GetValueOrDefault(key);
            bool dim = filter.Length > 0 && count == 0;
            if (UiStyle.Dew)
            {
                Nav.Children.Add(DewNav(key, title, glyph, on, filter.Length > 0 ? count : 0, dim));
                continue;
            }
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var icon = Theme.Glyph(glyph, 14, on ? Theme.P.Text : Theme.P.TextDim);
            icon.HorizontalAlignment = HorizontalAlignment.Left;
            icon.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(icon);
            var t = Theme.Label(title, 13, on ? Theme.P.Text : Theme.P.TextDim, on ? Theme.Semi : Theme.Regular, true);
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
            if (filter.Length > 0 && count > 0)
            {
                var c = Theme.Label(count.ToString(), 12, Theme.P.TextFaint, Theme.Medium);
                Grid.SetColumn(c, 2);
                g.Children.Add(c);
            }
            var item = new SmoothBorder
            {
                Height = 32,
                CornerRadius = Radii.Row(8),
                Margin = new Thickness(8, 1, 8, 1),
                Padding = new Thickness(12, 0, 12, 0),
                Background = on ? Theme.P.Selected : System.Windows.Media.Brushes.Transparent,
                Opacity = dim ? 0.45 : 1,
                Cursor = Cursors.Hand,
                Child = g,
            };
            if (!on)
            {
                item.MouseEnter += (_, _) =>
                {
                    item.Background = Theme.P.Hover;
                    icon.Foreground = t.Foreground = Theme.P.Text;
                };
                item.MouseLeave += (_, _) =>
                {
                    item.Background = System.Windows.Media.Brushes.Transparent;
                    icon.Foreground = t.Foreground = Theme.P.TextDim;
                };
            }
            string k = key;
            item.MouseLeftButtonUp += (_, e) =>
            {
                Go(k);
                e.Handled = true;
            };
            Nav.Children.Add(item);
        }
    }

    /// A sub-page in the list: indented under its parent with no icon, smaller, and its dot (an add-on running) at the end
    /// — or, while filtering, how many lines it has.
    private FrameworkElement SubNav(string key, string title, System.Windows.Media.Brush? mark, string filter)
    {
        bool on = filter.Length == 0 && key == current;
        int count = hits.GetValueOrDefault(key);
        if (UiStyle.Dew) return DewSubNav(key, title, mark, on, count, filter.Length > 0);
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var t = Theme.Label(title, 12.5, on ? Theme.P.Text : Theme.P.TextDim, on ? Theme.Semi : Theme.Regular, true);
        g.Children.Add(t);
        FrameworkElement? end = filter.Length > 0
            ? count > 0 ? Theme.Label(count.ToString(), 12, Theme.P.TextFaint, Theme.Medium) : null
            : mark is null ? null : new SmoothBorder { Width = 6, Height = 6, CornerRadius = new CornerRadius(3), Background = mark, VerticalAlignment = VerticalAlignment.Center };
        if (end is not null)
        {
            Grid.SetColumn(end, 1);
            g.Children.Add(end);
        }
        var item = new SmoothBorder
        {
            Height = 28,
            CornerRadius = Radii.Row(7),
            Margin = new Thickness(8, 0, 8, 1),
            Padding = new Thickness(36, 0, 14, 0),
            Background = on ? Theme.P.Selected : System.Windows.Media.Brushes.Transparent,
            Opacity = filter.Length > 0 && count == 0 ? 0.45 : 1,
            Cursor = Cursors.Hand,
            Child = g,
        };
        if (!on)
        {
            item.MouseEnter += (_, _) =>
            {
                item.Background = Theme.P.Hover;
                t.Foreground = Theme.P.Text;
            };
            item.MouseLeave += (_, _) =>
            {
                item.Background = System.Windows.Media.Brushes.Transparent;
                t.Foreground = Theme.P.TextDim;
            };
        }
        item.MouseLeftButtonUp += (_, e) =>
        {
            Go(key);
            e.Handled = true;
        };
        return item;
    }

    /// Opens a category (clears the filter first).
    public void Go(string key)
    {
        current = PageOf(key);
        sel = 0;
        if (lastFilter.Length > 0 && ClearFilter is not null) ClearFilter(); // rebuilds through the filter line
        else
        {
            lastFilter = "\0"; // a new page starts at its first line
            Build("");
        }
    }

    /// The mouse's back button: a sub-page goes to its parent, as the arrow at its top does (false: not on one, or the
    /// filter's matches are shown).
    public bool GoUp()
    {
        if (lastFilter.Length > 0 || pages.Find(p => p.key == current).parent is not { } up) return false;
        Go(up);
        return true;
    }

    private void Step(int d)
    {
        if (pages.Count == 0) return;
        int i = pages.FindIndex(p => p.key == current);
        Go(pages[((i < 0 ? 0 : i) + d + pages.Count) % pages.Count].key);
    }

    // ── dragging a line of an ordered list (홈 블록, 검색 결과 순서) ──
    private OrderedRows? dragList;
    private Row? dragRow;
    private string? dragKey;
    private Point dragFrom;
    private bool dragging, justDragged;
    private int dropAt = -1;

    /// The grip and ▲ ▼ at the end of an ordered list's line, then its switch (a home block's) or the room of one, so
    /// the controls of every ordered list stand in one column.
    private StackPanel OrderControls(OrderedRows list, string key, Switch? toggle)
    {
        var ctl = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var grip = Theme.Glyph('\uE700', 12, Theme.P.TextFaint);
        grip.VerticalAlignment = VerticalAlignment.Center;
        grip.Margin = new Thickness(0, 0, 8, 0);
        grip.ToolTip = Tr("끌어서 순서 바꾸기", "Drag to reorder");
        ctl.Children.Add(grip);
        ctl.Children.Add(ToolUi.Button('\uE70E', Tr("위로 (Ctrl+↑)", "Move Up (Ctrl+↑)"), () => MoveOrdered(list, key, -1)));
        ctl.Children.Add(ToolUi.Button('\uE70D', Tr("아래로 (Ctrl+↓)", "Move Down (Ctrl+↓)"), () => MoveOrdered(list, key, 1)));
        FrameworkElement end = toggle ?? new Border { Width = Switch.Wide };
        end.Margin = new Thickness(10, 0, 0, 0);
        ctl.Children.Add(end);
        return ctl;
    }

    /// An ordered list's line as placed (null: not shown): Ctrl+↑↓ moves it, and on the open page it drags.
    private void Ordered(Row? row, OrderedRows list, string key, string filter)
    {
        if (row is null) return;
        orderKeys[rows.Count - 1] = (list, key);
        if (filter.Length == 0) WireDrag(row, list, key);
    }

    private void WireDrag(Row r, OrderedRows list, string key)
    {
        list.Rows.Add((r, key));
        r.Cursor = Cursors.SizeNS;
        r.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject d && IsInside<Switch>(d)) return; // the switch stays a switch
            dragList = list;
            dragRow = r;
            dragKey = key;
            dragFrom = e.GetPosition(this);
            dragging = false;
        };
        r.PreviewMouseMove += (_, e) =>
        {
            if (dragRow != r || e.LeftButton != MouseButtonState.Pressed) return;
            var p = e.GetPosition(this);
            if (!dragging && Math.Abs(p.Y - dragFrom.Y) < 6) return;
            if (!dragging)
            {
                dragging = true;
                r.Opacity = 0.55;
                r.CaptureMouse();
            }
            ShowDrop(p);
        };
        r.PreviewMouseLeftButtonUp += (_, _) =>
        {
            if (dragRow != r) return;
            bool moved = dragging;
            r.ReleaseMouseCapture();
            r.Opacity = 1;
            int at = dropAt;
            string? k = dragKey;
            ClearDrop();
            dragRow = null;
            dragging = false;
            if (!moved || k is null || at < 0) return;
            justDragged = true;
            list.MoveTo(k, at);
            Dispatcher.BeginInvoke(() =>
            {
                Build(lastFilter);
                SelectOrdered(list.Id, k);
                host.Window.Refresh(true);
                justDragged = false;
            });
        };
    }

    /// The gap the line would land in, within its own list: a rose line on the top of the row it goes before (bottom of
    /// the last).
    private void ShowDrop(Point p)
    {
        ClearDrop();
        if (dragList is not { Rows.Count: > 0 } list) return;
        var lines = list.Rows;
        dropAt = lines.Count;
        for (int i = 0; i < lines.Count; i++)
        {
            var row = lines[i].row;
            double mid = row.TranslatePoint(new Point(0, row.ActualHeight / 2), this).Y;
            if (p.Y < mid)
            {
                dropAt = i;
                break;
            }
        }
        var target = dropAt < lines.Count ? lines[dropAt].row : lines[^1].row;
        target.BorderBrush = Theme.P.Accent;
        target.BorderThickness = dropAt < lines.Count ? new Thickness(0, 2, 0, 0) : new Thickness(0, 0, 0, 2);
    }

    private void ClearDrop()
    {
        if (dragList is null) return;
        foreach (var (row, _) in dragList.Rows) row.BorderThickness = new Thickness(0);
    }

    private static bool IsInside<T>(DependencyObject d) where T : DependencyObject
    {
        for (var x = d; x is not null; x = System.Windows.Media.VisualTreeHelper.GetParent(x) ?? LogicalTreeHelper.GetParent(x))
            if (x is T) return true;
        return false;
    }

    /// QA: a drag from one block to before another, as the mouse would.
    public void DragHomeForQa(string key, int before)
    {
        Home.MoveTo(key, before);
        Build(lastFilter);
    }

    /// QA: the page scrolled so a group's title is near the top, the end of the group above it showing.
    public void GroupForQa(string title) => ScrollGroup(title);

    private void ScrollGroup(string title, string? setting = null)
    {
        if (heads.Find(h => h.title == title).head is not { } head) return;
        // A settings shortcut must move Enter and the arrow keys too, not leave them on a switch off-screen.
        int index = rows.FindIndex(r => r.group == title && (setting is null || r.title == setting));
        if (index < 0) index = rows.FindIndex(r => r.group == title);
        if (index >= 0) Select(index, scroll: false);
        UpdateLayout();
        double top = head.TranslatePoint(new Point(0, 0), this).Y - 96;
        if (index >= 0)
        {
            var row = rows[index].row;
            double bottom = row.TranslatePoint(new Point(0, row.ActualHeight), this).Y;
            top = Math.Max(top, bottom + 24 - ViewportHeight);
        }
        ScrollToVerticalOffset(VerticalOffset + top);
    }

    private void MoveOrdered(OrderedRows list, string key, int d)
    {
        list.Step(key, d);
        Build(lastFilter);
        SelectOrdered(list.Id, key);
        host.Window.Refresh(true);
    }

    /// The line of `key` in the list `id` selected again, once the page is built anew.
    private void SelectOrdered(string id, string key)
    {
        if (orderKeys.FirstOrDefault(kv => kv.Value.list.Id == id && kv.Value.key == key) is { Value.list: not null } at) Select(at.Key);
    }

    /// `scroll`: brings the row into view (not for one the keyboard is already inside, which the focus scrolls to itself).
    private void Select(int i, bool scroll = true)
    {
        if (rows.Count == 0) return;
        sel = Math.Clamp(i, 0, rows.Count - 1);
        for (int k = 0; k < rows.Count; k++) rows[k].row.Selected = k == sel;
        if (scroll) rows[sel].row.BringIntoView();
        // the keyboard in another line's part (a chip, a link) goes back to the search box: Enter acts on the selected line
        // and typing goes on there
        if (Keyboard.FocusedElement is DependencyObject held && rows.Where((r, k) => k != sel && r.row.IsAncestorOf(held)).Any()) FocusFilter?.Invoke();
    }

    public bool HandleKey(Key key)
    {
        if (dropdowns.Find(d => d.IsOpen) is { } open) return open.HandleKey(key);
        if (Keyboard.FocusedElement is FrameworkElement { Tag: Func<Key, bool> numberKey } own) // typing in a number field, or a control that reads its own keys
        {
            if (numberKey(key)) return true;
            // a key such a control lets go held with Ctrl is the page's (its pages, the home lines), but a text box's caret takes it
            if (own is System.Windows.Controls.Primitives.TextBoxBase || (Keyboard.Modifiers & ModifierKeys.Control) == 0) return false;
        }
        if (Keyboard.FocusedElement is KeyRecorder { IsListening: true }) return true; // a shortcut being pressed in reads its own keys
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0, shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        switch (key)
        {
            case Key.Tab when ctrl:
                Step(shift ? -1 : 1);
                return true;
            case Key.PageDown when ctrl:
                Step(1);
                return true;
            case Key.PageUp when ctrl:
                Step(-1);
                return true;
            case Key.Up when ctrl:
            case Key.Down when ctrl:
                if (orderKeys.TryGetValue(sel, out var line)) MoveOrdered(line.list, line.key, key == Key.Up ? -1 : 1);
                return true;
            case Key.Down:
                Select(sel + 1 >= rows.Count ? 0 : sel + 1);
                return true;
            case Key.Up:
                Select(sel - 1 < 0 ? rows.Count - 1 : sel - 1);
                return true;
            case Key.Enter:
                if (TutorialParts.TakesEnter(Keyboard.FocusedElement)) return false; // a chip or link with the keyboard runs itself
                if (sel >= 0 && sel < rows.Count) rows[sel].toggle?.Invoke();
                return true;
            case Key.Left:
            case Key.Right:
                if (sel >= 0 && sel < rows.Count && rows[sel].step is { } step) return step(key == Key.Right ? 1 : -1);
                return false;
        }
        return false;
    }

    /// QA: open a category by key.
    public void GoForQa(string key) => Go(key);

    /// Whether the list has the page a key goes to (an older layout's key as PageOf maps it; an add-on's while it is
    /// listed): a page asked for from outside (SettingsHandoff) opens only then.
    public bool Has(string key)
    {
        string to = PageOf(key);
        return pages.Exists(p => p.key == to);
    }

    /// QA: selects a row (from the end when negative), which scrolls it into view.
    public void SelectForQa(int i) => Select(i < 0 ? rows.Count + i : i);
}
