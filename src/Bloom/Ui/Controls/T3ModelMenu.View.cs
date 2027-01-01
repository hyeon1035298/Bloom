using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Search;
using Entry = Bloom.Ai.T3Catalog.Entry;

namespace Bloom.Ui;

/// Three panes and a foot. The panes keep their size while one types, looks at another AI or sets a level.
internal sealed partial class T3ModelMenu
{
    private const double SourcesWidth = 196, ModelsWidth = 270, LevelsWidth = 206;
    private const double FootHeight = 56;

    /// A row of the models pane: its AI's mark, bare.
    private const double ModelMark = 15;

    /// The panes show as many rows as the longest list has, between these; a longer list scrolls.
    private const int FewestRows = 5, MostRows = 7;

    private readonly PickerField search = new(Tr("모델 찾기", "Find a model"));
    private readonly ChoiceList sources = new();
    private readonly StackPanel items = new(), options = new();
    private readonly StackPanel toggles = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock levelsHead = PickerSpace.Note("");
    private readonly TextBlock usageHead = PickerSpace.Note("");
    private readonly List<PickerRow> rows = new();
    private readonly Grid panes = new();
    private ScrollViewer results = null!;

    /// T3's accounts by their instance: what is left of each, as a percentage.
    private Dictionary<string, double> left = new();

    internal SmoothBorder Build()
    {
        panes.UseLayoutRounding = true;
        search.Changed = Filter;
        search.Digit = n =>
        {
            if (loading || n > shown.Count) return false;
            Stage(shown[n - 1]);
            return true;
        };
        delay.Tick += SearchMore;
        results = PickerSpace.Scroller(items);
        var first = Pane(SourcesHead(), PickerSpace.Scroller(sources));
        Add(first, SourcesWidth);
        Add(Pane(search, results), ModelsWidth);
        levelsHead.Margin = new Thickness(PickerSpace.HeadPad, 0, PickerSpace.HeadPad, 0);
        Add(Pane(levelsHead, PickerSpace.Scroller(options)), LevelsWidth);
        ShowRefresh(first);

        var card = new DockPanel();
        KeyboardNavigation.SetTabNavigation(card, KeyboardNavigationMode.Cycle);
        card.PreviewKeyDown += (_, e) =>
        {
            if (HandleKey(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers)) e.Handled = true;
        };
        var foot = Foot();
        DockPanel.SetDock(foot, Dock.Bottom);
        card.Children.Add(foot);
        card.Children.Add(panes);
        StartBrowsing();
        return MenuCard.Make(card, new Thickness(0));

        void Add(FrameworkElement pane, double width)
        {
            pane.Width = width;
            panes.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var edge = new Border { Child = pane, BorderBrush = Theme.P.Line, BorderThickness = new Thickness(panes.Children.Count == 0 ? 0 : 1, 0, 0, 0) };
            Grid.SetColumn(edge, panes.Children.Count);
            panes.Children.Add(edge);
        }
    }

    private void StartBrowsing()
    {
        if (!loading)
        {
            var all = MenuCatalog.Providers;
            instance = Local ? LocalSide(chosen) : AiModels.T3Parts(chosen) is { } part && all.Any(x => x.Instance == part.Instance && x.Selectable)
                ? part.Instance : all.FirstOrDefault(x => x.Selectable)?.Instance;
        }
        panes.Height = PickerSpace.Pane(RowsShown());
        popup.Refit();
        PaintSources();
        Filter();
        if (rows.Count > index) rows[index].BringIntoView();
    }

    /// Of every AI and model, so that looking at another one moves nothing; while T3 is read, of what it had before.
    private int RowsShown()
    {
        if (loading && chats.Catalog is null) return FewestRows;
        var (listed, models, levels) = Longest();
        return Math.Clamp(Math.Max(listed, Math.Max(models, levels)), FewestRows, MostRows);
    }

    /// The rows of each pane's longest list.
    private (int Listed, int Models, int Levels) Longest()
    {
        var all = MenuCatalog.Providers.Where(p => p.Selectable).ToList();
        return (all.Count + (Local && AddTools is null ? 0 : 1),
            all.Select(p => p.Models.Count).DefaultIfEmpty().Max(),
            all.SelectMany(p => p.Models).Select(LevelCount).DefaultIfEmpty().Max());
    }

    private static DockPanel Pane(FrameworkElement head, FrameworkElement list)
    {
        var pane = new DockPanel { Margin = new Thickness(0, PickerSpace.Top, 0, PickerSpace.Bottom - PickerSpace.RowGap) };
        var top = new Border { Child = head, Height = PickerSpace.Head, Margin = new Thickness(PickerSpace.Side, 0, PickerSpace.Side, PickerSpace.HeadGap) };
        DockPanel.SetDock(top, Dock.Top);
        pane.Children.Add(top);
        if (list is ScrollViewer { Content: FrameworkElement rows }) rows.Margin = new Thickness(PickerSpace.Side, 0, PickerSpace.Side, 0);
        pane.Children.Add(list);
        return pane;
    }

    // ── the AIs ─────────────────────────────────────────────────────────────────────────────────
    private readonly SmoothBorder reload = new()
    {
        Width = 24,
        Height = 24,
        CornerRadius = Radii.Control(24),
        Background = Brushes.Transparent,
        Cursor = Cursors.Hand,
        Opacity = 0,
        Margin = new Thickness(6, 0, 0, 0),
        VerticalAlignment = VerticalAlignment.Center,
    };

    private Grid SourcesHead()
    {
        var head = new Grid { Margin = new Thickness(PickerSpace.HeadPad, 0, PickerSpace.HeadPad, 0) };
        var name = new StackPanel { Orientation = Orientation.Horizontal };
        name.Children.Add(PickerSpace.Note("AI"));
        name.Children.Add(reload);
        head.Children.Add(name);
        usageHead.HorizontalAlignment = HorizontalAlignment.Right;
        head.Children.Add(usageHead);
        return head;
    }

    /// 새로고침 stands beside the header while the pointer is over the AIs (Ctrl+R anywhere).
    private void ShowRefresh(FrameworkElement pane)
    {
        string tip = Tr("새로고침", "Refresh");
        var icon = Theme.Glyph(G.Refresh, 12, Theme.P.TextDim);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;
        reload.Child = icon;
        reload.ToolTip = tip + " (Ctrl+R)";
        System.Windows.Automation.AutomationProperties.SetName(reload, tip);
        reload.MouseEnter += (_, _) => reload.Background = Theme.P.Hover;
        reload.MouseLeave += (_, _) => reload.Background = Brushes.Transparent;
        reload.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            Reload();
        };
        pane.MouseEnter += (_, _) => reload.Opacity = 1;
        pane.MouseLeave += (_, _) => reload.Opacity = 0;
    }

    private void PaintSources()
    {
        sources.Children.Clear();
        sources.Choose(null, null);
        usageHead.Text = "";
        if (loading) return;
        if (!Local)
        {
            var star = Icons.OnTile(Theme.Glyph(G.StarFill, Icons.TileGlyph(PickerSpace.Tile), Theme.P.TileFg), PickerSpace.Tile);
            FrameworkElement lead = star;
            sources.Children.Add(new PickerRow(lead, Tr("즐겨찾기", "Favorites"), () => Browse(null), tiled: true) { Chosen = instance is null });
        }
        foreach (var provider in MenuCatalog.Providers.Where(p => p.Selectable))
        {
            var known = LeftOf(provider);
            var row = new PickerRow(Tile(provider), provider.Name, () => Browse(provider.Instance), tiled: true) { ToolTip = provider.Name };
            if (known is { } amount)
            {
                if (usageHead.Text.Length == 0) usageHead.Text = Settings.Current.UsageLeft ? Tr("남음", "Remaining") : Tr("사용", "Used");
                row.End(PickerSpace.Note(Math.Round(Settings.Current.UsageLeft ? amount : 100 - amount).ToString("0", CultureInfo.InvariantCulture) + "%"));
            }
            row.Chosen = instance == provider.Instance;
            sources.Children.Add(row);
        }
        sources.Choose(sources.Children.OfType<PickerRow>().FirstOrDefault(r => r.Chosen), instance ?? ""); // "": the favorites
        if (AddTools is null) return;
        var plus = Icons.OnTile(Theme.Glyph(G.Download, Icons.TileGlyph(PickerSpace.Tile), Theme.P.TileFg), PickerSpace.Tile);
        sources.Children.Add(new PickerRow(plus, Tr("AI 도구 설치", "Install AI Tools"), () =>
        {
            Dismiss(cancel: true);
            AddTools();
        }, tiled: true));
    }

    private double? LeftOf(T3Provider provider) => Local ? PickerUsage.OfBloom(thread, provider.Instance)
        : left.TryGetValue(provider.Instance, out double known) ? known : null;

    /// The AI's mark on its tile.
    private static FrameworkElement Tile(T3Provider provider)
    {
        double size = PickerSpace.Tile;
        if (KindOf(provider) is not { } kind) return Icons.OnTile(Letter(provider, Icons.TileGlyph(size)), size);
        return AiMark.Tile(kind, size);
    }

    /// Whose AI a provider is: its driver's, else the one all its models are.
    private static string? KindOf(T3Provider provider) => T3Usage.KindOf(provider.Driver) ??
        (provider.Models.Select(m => MarkOf(provider, m.Id)).Distinct().Take(2).ToList() is [{ } only] ? only : null);

    private static string? MarkOf(T3Provider provider, string model) =>
        T3Usage.KindOf(provider.Driver) ?? AiMark.KindOf(AiModels.IsApi(model) || AiModels.IsOmp(model) ? model : AiModels.T3(provider.Instance, model));

    /// A provider with no mark of its own: the first letter of its name.
    private static TextBlock Letter(T3Provider provider, double size)
    {
        string title = provider.Name.Trim();
        return Theme.T(title.Length > 0 ? StringInfo.GetNextTextElement(title) : provider.Driver, size, Theme.P.TileFg, Theme.Medium, false);
    }

    // ── the models of the AI looked at ──────────────────────────────────────────────────────────
    private void PaintModels()
    {
        items.Children.Clear();
        shown.Clear();
        rows.Clear();
        if (loading)
        {
            items.Children.Add(Said(Tr("불러오는 중…", "Loading…")));
            PaintOptions();
            return;
        }
        shown.AddRange(MenuCatalog.Entries(instance, search.Text, matches));
        var repeated = shown.GroupBy(e => e.Name).Where(group => group.Skip(1).Any()).Select(group => group.Key).ToHashSet();
        foreach (var entry in shown) items.Children.Add(ModelRow(entry, repeated.Contains(entry.Name)));
        index = Math.Max(0, shown.FindIndex(x => IdOf(x) == chosen));
        if (rows.Count == 0) items.Children.Add(Said(search.Text.Length == 0 ? Tr("모델 없음", "No model") : Tr("결과 없음", "No results")));
        PaintCursor();
        PaintOptions();
    }

    /// The plane lies on the model Enter applies, and the keyboard can be on no other one: Tab goes by the models without
    /// choosing another.
    private void PaintCursor()
    {
        for (int i = 0; i < rows.Count; i++) rows[i].Chosen = rows[i].Focusable = i == index;
    }

    /// `twice`: another AI in the list has a model of the same name, so the row says whose it is.
    private PickerRow ModelRow(Entry item, bool twice)
    {
        string? kind = MarkOf(item.Provider, item.Model.Id);
        FrameworkElement mark = kind is null ? Letter(item.Provider, ModelMark) : AiMark.Of(kind, ModelMark);
        var row = new PickerRow(mark, ShortName(item.Name), () => Stage(item)) { ToolTip = About(item) };
        if (twice && AccountName(item.Provider, kind) is { Length: > 0 } account)
        {
            var whose = PickerSpace.Note(account);
            whose.MaxWidth = 72;
            row.End(whose);
        }
        if (IdOf(item) == initial) row.End(PickerSpace.Tick());
        row.End(PickerSpace.Digit(rows.Count));
        rows.Add(row);
        return row;
    }

    /// What tells an account from another of the same AI, whose mark stands in the row: "Claude 업무" → "업무", and
    /// nothing for the one that has the AI's name alone.
    private static string AccountName(T3Provider provider, string? kind)
    {
        string name = provider.Name.Trim(), ai = kind is null ? "" : ChatSides.KindName(kind);
        return ai.Length > 0 && (name + " ").StartsWith(ai + " ", StringComparison.OrdinalIgnoreCase) ? name[ai.Length..].Trim() : name;
    }

    /// What the row leaves out: the AI, the model's whole name, 즐겨찾기 and the settings that have a single value.
    private static string About(Entry item)
    {
        var lines = new List<string> { item.Provider.Name, item.Name };
        if (item.Model.Favorite) lines.Add(Tr("즐겨찾기", "Favorites"));
        foreach (var option in item.Model.Options.Where(o => !o.Boolean && o.Values.Count == 1))
            lines.Add(T3Catalog.EffortIds.Contains(option.Id)
                ? Tr("생각 수준", "Thinking level") + " " + AiModels.EffortName(option.Values[0])
                : OptionName(option.Id) + " " + OptionName(option.Values[0]));
        return string.Join("\n", lines);
    }

    /// Words in a pane's list where rows would be.
    private static TextBlock Said(string text)
    {
        var words = PickerSpace.Note(text);
        words.TextWrapping = TextWrapping.Wrap;
        words.Margin = new Thickness(PickerSpace.RowPad, 9, PickerSpace.RowPad, 9);
        return words;
    }

    // ── the foot ────────────────────────────────────────────────────────────────────────────────
    private FrameworkElement Foot()
    {
        var line = new DockPanel { Height = FootHeight, Margin = new Thickness(PickerSpace.Side + PickerSpace.RowPad, 0, 12, 0), LastChildFill = false };
        line.Children.Add(toggles);
        var apply = PickerButtons.Apply(Tr("적용", "Apply"), "Enter", Commit);
        DockPanel.SetDock(apply, Dock.Right);
        line.Children.Add(apply);
        var cancel = PickerButtons.Cancel(() => Dismiss(cancel: true));
        DockPanel.SetDock(cancel, Dock.Right);
        line.Children.Add(cancel);
        return new Border { Child = line, BorderBrush = Theme.P.Line, BorderThickness = new Thickness(0, 1, 0, 0) };
    }
}
