using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

internal sealed partial class Launcher
{
    private static double RailHeaderTop => PageInset + (LauncherSpace.Bar - BarButtonSize) / 2;
    private static double RailFieldTop => RailHeaderTop + BarButtonSize + 12;
    private static readonly Geometry RailGlyph = Geometry.Parse(
        "M4,1.5 H12 A2.5,2.5 0 0 1 14.5,4 V12 A2.5,2.5 0 0 1 12,14.5 H4 A2.5,2.5 0 0 1 1.5,12 V4 A2.5,2.5 0 0 1 4,1.5 Z M6.5,1.5 V14.5");
    private (string Lang, Mode Mode, string Entries, bool Editing, bool Dark, int Theme)? railKey;
    private (Settings From, int Version, string List)? railEntries;
    private ScrollViewer? railList;
    private RailEntries? railItems; // what railList scrolls
    private InvokeBorder? railAdd; // the + at the end of the 도구 heading
    private readonly ContentControl railAccount = new() { Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Stretch };
    private (string Account, string Title, string Counted, string Detail, string Tip, double Share, Fullness Level, int Theme)? railReading;

    /// `title`: the name is that of the card it heads.
    private static InvokeBorder WorkspaceButton(char glyph, string name, Action invoke, bool caption = false,
        bool selected = false, double size = 14, bool command = false, bool title = false)
    {
        var p = Theme.P;
        var root = new DockPanel { LastChildFill = caption };
        if (command) root.Children.Add(CommandGrid.Badge(IconSpec.Of(glyph)));
        else
        {
            var ink = selected ? p.Text : p.TextDim;
            FrameworkElement icon = glyph == G.Sparkle ? Theme.Sparkle(12, ink) : Theme.Glyph(glyph, size, ink);
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            root.Children.Add(new Grid { Width = caption ? 18 : 28, Children = { icon } });
        }
        if (caption)
        {
            bool strong = selected || command || title;
            var label = Theme.Label(name, TextSize.Note, strong ? p.Text : p.TextDim, strong ? Theme.Semi : Theme.Medium, ellipsis: true);
            label.Margin = new Thickness(7, 0, 4, 0);
            label.VerticalAlignment = VerticalAlignment.Center;
            root.Children.Add(label);
        }
        Brush face = selected ? p.ContrastTheme || !p.Dark ? p.Selected : p.Card : Brushes.Transparent;
        var b = new InvokeBorder(invoke)
        {
            CornerRadius = caption ? Radii.Row : Radii.Control(28),
            Height = caption ? 30 : 28,
            Padding = caption ? new Thickness(6, 0, 7, 0) : default,
            Child = root,
            Cursor = Cursors.Hand,
            Background = face,
            ChoiceOutline = selected,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = caption ? HorizontalAlignment.Stretch : HorizontalAlignment.Center,
        };
        if (!caption) { b.Width = 28; b.ToolTip = name; }
        AutomationProperties.SetName(b, name);
        ButtonPress.On(b, over => b.Background = over ? selected ? p.TileOn : p.Hover : face).Click = invoke;
        b.TakeKeyboard();
        return b;
    }

    /// The rail as the launcher is now. Another language or look makes all of it anew; another view or list of entries only
    /// the rows, in the list that stays, so that the ground of the choice can go from the last entry to the next.
    private void UpdateRail()
    {
        var key = (Lang.Code, Mode, RailList(), EditsHome, Theme.P.Dark, Theme.Changes);
        if (railKey != key)
        {
            bool look = railKey is not { } was || (was.Lang, was.Dark, was.Theme) != (Lang.Code, Theme.P.Dark, Theme.Changes);
            railKey = key;
            if (railHost.IsKeyboardFocusWithin) FocusBox();
            if (look)
            {
                double at = railList?.VerticalOffset ?? 0;
                railHost.Children.Clear();
                railHost.Children.Add(BuildRail());
                railList!.ScrollToVerticalOffset(at);
            }
            FillRail();
        }
        UpdateRailAccount();
    }

    /// The entries' list and which of them can be offered, written out for the rail's key. Both are only made of settings
    /// (the list, the features off, the lab, the add-ons on), so they are looked at again after a save, not at each letter.
    private string RailList()
    {
        var (from, version) = (Settings.Current, Settings.Version);
        if (railEntries is not { } known || known.From != from || known.Version != version)
            railEntries = known = (from, version, string.Join(',', SidebarCommands.Ids) + "|" + string.Join(',', SidebarCommands.Offered().Select(e => e.Id)));
        return known.List;
    }

    private FrameworkElement BuildRail()
    {
        var p = Theme.P;
        var pane = new DockPanel { Margin = new Thickness(9, 0, 8, 9) };
        void Part(UIElement child, Dock side)
        {
            DockPanel.SetDock(child, side);
            pane.Children.Add(child);
        }

        // The empty strip above the title drags the window too.
        var header = new Border { Height = RailFieldTop, Padding = new Thickness(39, RailHeaderTop, 0, 12), Background = Brushes.Transparent };
        MakeHandle(header);
        var title = Theme.Label("Bloom", 14, p.Text, Theme.Medium);
        title.VerticalAlignment = VerticalAlignment.Center;
        header.Child = title;
        Part(header, Dock.Top);

        var bottom = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        string themeName = Tr("화면 모드", "Color Mode");
        InvokeBorder? theme = null;
        theme = WorkspaceButton(p.Dark ? '\uE706' : '\uE708', themeName, PickTheme);
        void PickTheme()
        {
            ActionItem Option(string value, string title, char icon) => new()
            {
                Title = title,
                Glyph = icon,
                StayOpen = true,
                On = Settings.Current.Theme == value,
                Run = () => { if (Settings.Current.Theme != value) SettingEffects.Theme(value); },
            };
            var choices = new System.Collections.Generic.List<ActionItem>
            {
                Option("system", Tr("시스템", "System"), G.Sliders),
                Option("light", Tr("밝게", "Light"), '\uE706'),
                Option("dark", Tr("어둡게", "Dark"), '\uE708'),
            };
            Choose(themeName, choices, theme, Math.Max(0, choices.FindIndex(a => a.On)));
        }
        DockPanel.SetDock(theme, Dock.Right);
        bottom.Children.Add(theme);
        bottom.Children.Add(RailRow(G.Settings, Tr("설정", "Settings"), host.OpenSettings));
        Part(bottom, Dock.Bottom);
        if (railAccount.Parent is Panel before) before.Children.Remove(railAccount);
        Part(railAccount, Dock.Bottom);

        var list = railList = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
            Focusable = false,
        };
        list.Content = railItems = new RailEntries(list) { Reordered = MoveRailEntry, RightClicked = OpenRailEntryMenu };
        list.SizeChanged += (_, e) =>
        {
            if (e.HeightChanged) FitRailGaps();
        };
        pane.Children.Add(list);
        return pane;
    }

    private static InvokeBorder RailRow(char icon, string name, Action action, bool chosen = false)
    {
        var row = WorkspaceButton(icon, name, action, caption: true, selected: chosen);
        row.Padding = new Thickness(14, 0, 7, 0);
        return row;
    }

    /// 홈 and 홈 편집 among the rail's choices, where the others go by their commands' ids.
    private const string RailHome = "rail:home", RailEdit = "rail:edit";

    /// The rail's rows as the launcher is now, in the place of those there.
    private void FillRail()
    {
        var items = railItems!;
        items.Clear();
        // A row that opens a view here: it is the chosen one while that view shows (`on`), and its page steps in from it.
        (InvokeBorder Row, Action Run) View(string id, char icon, string name, Action open, bool on)
        {
            InvokeBorder row = null!;
            void Run() => TurnFromRail(row, open);
            row = RailRow(icon, name, Run, on);
            if (on) items.Choose(row, id);
            return (row, Run);
        }
        void Entries(bool top)
        {
            foreach (var (id, title, glyph) in SidebarCommands.Shown(top))
            {
                void Open() => RunRailEntry(id);
                var (row, run) = RailViewOf(id) is { } view ? View(id, glyph, title, Open, view == Mode) : (RailRow(glyph, title, Open), Open);
                items.Add(id, row, run);
            }
        }
        void Group(string name, InvokeBorder? end = null)
        {
            var line = new DockPanel { Margin = new Thickness(6, RailGroupGap, 0, 0), Height = 28 };
            var words = Theme.Label(name, 12, Theme.P.TextFaint, Theme.Medium);
            words.VerticalAlignment = VerticalAlignment.Center;
            if (end is not null)
            {
                DockPanel.SetDock(end, Dock.Right);
                line.Children.Add(end);
            }
            line.Children.Add(words);
            items.Rows.Add(line);
        }
        items.Rows.Add(View(RailHome, '\uE80F', Tr("홈", "Home"), () =>
        {
            if (HomeEditing) ToggleHomeEdit();
            if (!AtHome) Go(Mode.Root);
            else { SetInsights(false); FocusBox(); scroll.ScrollToTop(); }
        }, Mode == Mode.Root && !HomeEditing).Row);
        Entries(top: true);
        railAdd = WorkspaceButton(G.Add, Tr("명령 고르기", "Choose Commands"), () => PickRailEntries());
        Group(Tr("도구", "Tools"), railAdd);
        Entries(top: false);
        Group("Bloom");
        items.Rows.Add(RailRow(G.Plug, Tr("애드온", "Add-ons"), () => host.OpenSettings("addons")));
        items.Rows.Add(View(RailEdit, G.Pen, Tr("홈 편집", "Edit Home"), () => { SetInsights(false); ToggleHomeEdit(); }, EditsHome).Row);
        FitRailGaps();
    }

    /// The room over a heading of the rail, where the window is high enough for it.
    private const double RailGroupGap = 10;

    /// Give back the two section gaps before clipping the last command above the account.
    private void FitRailGaps()
    {
        if (railList is not { ActualHeight: > 0 and var room } || railItems is null) return; // not laid out yet: it is as it gets its size
        var headings = railItems.Rows.OfType<DockPanel>().ToArray();
        double rows = railItems.Rows.OfType<FrameworkElement>().Sum(row => row.Height);
        double gap = Math.Clamp(Math.Floor((room - rows) / headings.Length), 0, RailGroupGap);
        foreach (var line in headings) line.Margin = new Thickness(6, gap, 0, 0);
    }

    private void FocusHomeSearch()
    {
        if (HomeEditing) ToggleHomeEdit();
        if (Mode != Mode.Root) Go(Mode.Root);
        SetInsights(false);
        FocusBox();
        box.SelectAll();
    }

    /// What the sides of the rail and of its card, the chevron and the gap before the figure take beside the card's name and figure.
    private const double RailCardSides = 70;

    private void UpdateRailAccount()
    {
        // Respect hidden accounts and disabled blocks. Never wake a provider to paint the rail.
        if (workspace.ActualHeight is > 0 and < 610)
        {
            railAccount.Visibility = Visibility.Collapsed;
            return;
        }
        var first = UsageParts.Readings().FirstOrDefault();
        if (first?.Page is not { } page)
        {
            railAccount.Visibility = Visibility.Collapsed;
            return;
        }
        railAccount.Visibility = Visibility.Visible;
        string percent = page.Main.Percent + "%  ", counted = percent + page.Counted;
        string detailText = string.Join("   ", page.Others.Take(2).Select(l => l.Short + " " + l.Percent + "%"));
        // Where the rail is too narrow for both, the figure only says which limit it is of, as those under it do, and the name stays whole.
        bool whole = TextWidth.Of(first.Title, TextSize.Note, Theme.Medium) + TextWidth.Of(counted, TextSize.Small, Theme.Medium) <= railHost.Width - RailCardSides;
        string figureText = whole ? counted : percent + page.Main.Short;
        var reading = (first.Key, first.Title, figureText, detailText, first.Tip, page.Main.Share, page.Main.Level, Theme.Changes);
        if (railReading == reading) return;
        railReading = reading;
        var p = Theme.P;
        var block = new StackPanel();
        var heading = new DockPanel { Height = 18 };
        var chevron = Theme.Glyph(G.Right, 10, p.TextFaint);
        chevron.Margin = new Thickness(10, 0, 4, 0);
        DockPanel.SetDock(chevron, Dock.Right);
        heading.Children.Add(chevron);
        if (detailText.Length > 0)
        {
            var figure = Theme.Label(figureText, TextSize.Small, p.TextDim, Theme.Medium, ellipsis: true);
            figure.MaxWidth = 130;
            figure.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(figure, Dock.Right);
            heading.Children.Add(figure);
        }
        heading.Children.Add(Theme.Label(first.Title, TextSize.Note, p.Text, Theme.Medium, ellipsis: true));
        block.Children.Add(heading);
        var detail = Theme.Label(detailText.Length > 0 ? detailText : counted, TextSize.Small, p.TextDim, Theme.Medium, ellipsis: true);
        detail.Margin = new Thickness(0, 6, 0, 12);
        block.Children.Add(detail);
        block.Children.Add(GaugeBar.Compact(page.Main.Share, page.Main.Level));
        Action show = () => host.OpenSettings("accounts");
        var tile = new InvokeBorder(show)
        {
            Child = block,
            Padding = new Thickness(10, 10, 10, 14),
            CornerRadius = Radii.Card,
            BorderThickness = new Thickness(1),
            BorderBrush = p.Line,
            Background = p.Card,
            Margin = new Thickness(0, 8, 0, 2),
            ToolTip = first.Tip,
            Cursor = Cursors.Hand,
        };
        AutomationProperties.SetName(tile, (first.Title + " " + counted + " " + detailText).TrimEnd());
        ButtonPress.On(tile, over => tile.Background = over ? p.Raised : p.Card).Click = show;
        tile.TakeKeyboard();
        railAccount.Content = tile;
    }
}
