using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Ai;
using Bloom.Search;
using Entry = Bloom.Ai.T3Catalog.Entry;

namespace Bloom.Ui;

/// The three panes stay the same size while filtering, switching accounts or selecting an option.
internal sealed partial class T3ModelMenu
{
    private readonly TextBlock hint = Label(Tr("찾기", "Search"), dim: true);
    private readonly TextBlock caption = Label("", dim: true), modelName = Label("", 11, dim: true);
    private readonly ScrollViewer providers = Scroller();
    private readonly Grid heading = new();
    private readonly ContentControl apply = new();
    private static GridLength Star => new(1, GridUnitType.Star);

    internal SmoothBorder Build()
    {
        var p = Theme.P;
        var grid = new Grid { Height = 348, UseLayoutRounding = true };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(45) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = Star });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(184) });
        KeyboardNavigation.SetTabNavigation(grid, KeyboardNavigationMode.Cycle);
        grid.PreviewKeyDown += (_, e) =>
        {
            if (HandleKey(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers)) e.Handled = true;
        };
        var icons = Pane(grid, 0);
        var center = Pane(grid, 1);
        var right = Pane(grid, 2);
        DockTo(icons, Tile(G.Refresh, Tr("새로고침", "Refresh"), Reload), Dock.Bottom);
        providers.Content = rail;
        icons.Children.Add(providers);

        var line = new DockPanel { Height = 41, Margin = new Thickness(10, 0, 10, 0) };
        var lens = Theme.Glyph(G.Search, 13, p.TextDim);
        lens.Margin = new Thickness(1, 0, 6, 0);
        DockTo(line, lens, Dock.Left);
        DockTo(line, apply, Dock.Right);
        var field = new Grid();
        search.Template = Launcher.BareTextBox();
        search.BorderThickness = new Thickness(0);
        search.Background = Brushes.Transparent;
        search.CaretBrush = p.Accent;
        search.Foreground = p.Text;
        search.SelectionBrush = p.Selection;
        search.VerticalContentAlignment = VerticalAlignment.Center;
        search.FontFamily = Theme.Sans;
        search.FontSize = 13;
        search.TextChanged += (_, _) => Filter();
        AutomationProperties.SetName(search, Tr("찾기", "Search"));
        hint.IsHitTestVisible = false;
        field.Children.Add(hint);
        field.Children.Add(search);
        line.Children.Add(field);
        DockTo(center, Rule(line, top: false, accent: true), Dock.Top);
        DockTo(center, foot, Dock.Bottom);
        results.Content = items;
        items.Margin = new Thickness(6, 8, 6, 8);
        center.Children.Add(results);

        heading.Height = 41;
        heading.Margin = new Thickness(12, 0, 12, 0);
        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = Star });
        modelName.HorizontalAlignment = HorizontalAlignment.Right;
        modelName.Margin = new Thickness(7, 0, 0, 0);
        Grid.SetColumn(modelName, 1);
        heading.Children.Add(caption);
        heading.Children.Add(modelName);
        DockTo(right, Rule(heading, top: false), Dock.Top);
        DockTo(right, extra, Dock.Bottom);
        levels.Content = options;
        options.Margin = new Thickness(5, 7, 5, 7);
        right.Children.Add(levels);

        delay.Tick += SearchMore;
        StartBrowsing();
        return MenuCard.Make(grid, new Thickness(0), width: 546);
    }

    private void StartBrowsing()
    {
        if (loading) { Paint(); return; }
        var all = MenuCatalog.Providers;
        instance = Local ? LocalSide(chosen) : AiModels.T3Parts(chosen) is { } part && all.Any(x => x.Instance == part.Instance && x.Selectable)
            ? part.Instance : all.FirstOrDefault(x => x.Selectable)?.Instance;
        Filter();
        if (rows.Count > index) rows[index].BringIntoView();
    }

    private static ScrollViewer Scroller()
    {
        var viewer = new ScrollViewer
        {
            Focusable = false,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Template = Launcher.ThinScroll(),
        };
        ThinThumb.Menu(viewer);
        return viewer;
    }

    private static DockPanel Pane(Grid grid, int column)
    {
        var pane = new DockPanel();
        var edge = new Border { Child = pane, BorderBrush = Theme.P.Line, BorderThickness = new Thickness(column == 0 ? 0 : 1, 0, 0, 0) };
        Grid.SetColumn(edge, column);
        grid.Children.Add(edge);
        return pane;
    }

    private static void DockTo(DockPanel panel, FrameworkElement child, Dock dock)
    {
        DockPanel.SetDock(child, dock);
        panel.Children.Add(child);
    }

    private static Border Rule(FrameworkElement content, bool top = true, bool accent = false) => new()
    {
        Child = content,
        BorderBrush = accent ? Theme.P.Accent : Theme.P.Line,
        BorderThickness = new Thickness(0, top ? 1 : 0, 0, top ? 0 : 1),
    };

    private static TextBlock Label(string text, double size = 13, bool dim = false)
    {
        var label = Theme.T(text, size, dim ? Theme.P.TextDim : Theme.P.Text, dim ? Theme.Regular : Theme.Medium);
        label.VerticalAlignment = VerticalAlignment.Center;
        return label;
    }

    private static SmoothBorder Button(FrameworkElement child, string name, Action run, double height = 33, bool active = false)
    {
        var fill = active ? Theme.P.Selected : Brushes.Transparent;
        var button = new SmoothBorder
        {
            Child = child,
            Cursor = Cursors.Hand,
            Focusable = true,
            Tag = run,
            Height = height,
            Role = () => Radii.Control(6, height),
            ToolTip = name,
            Background = fill,
            Padding = new Thickness(7, 0, 7, 0),
        };
        AutomationProperties.SetName(button, name);
        button.MouseEnter += (_, _) => button.Background = Theme.P.Hover;
        button.MouseLeave += (_, _) => button.Background = fill;
        button.GotKeyboardFocus += (_, _) => button.Background = Theme.P.Selected;
        button.LostKeyboardFocus += (_, _) => button.Background = fill;
        button.MouseLeftButtonUp += (_, e) => { e.Handled = true; run(); };
        button.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Space) return;
            e.Handled = true;
            run();
        };
        return button;
    }

    private static SmoothBorder Tile(char glyph, string title, Action run, bool active = false) =>
        Tile(Theme.Glyph(glyph, 17, Theme.P.Text), title, run, active);

    private static SmoothBorder Tile(FrameworkElement mark, string title, Action run, bool active)
    {
        mark.HorizontalAlignment = HorizontalAlignment.Center;
        mark.VerticalAlignment = VerticalAlignment.Center;
        var button = Button(mark, title, run, 35, active);
        button.Margin = new Thickness(4, 3, 4, 2);
        button.Padding = new Thickness(0);
        return button;
    }

    private static FrameworkElement Logo(T3Provider p, double size)
    {
        if (p.Driver == "claudeAgent")
        {
            var symbol = new Grid { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
            var orange = new SolidColorBrush(Theme.P.Dark ? Color.FromRgb(233, 134, 94) : Color.FromRgb(185, 79, 41));
            orange.Freeze();
            for (int i = 0; i < 6; i++)
                symbol.Children.Add(new Border
                {
                    Width = size * 0.105,
                    Height = size * (i % 2 == 0 ? 1 : 0.92),
                    CornerRadius = new CornerRadius(1),
                    Background = orange,
                    RenderTransformOrigin = new Point(0.5, 0.5),
                    RenderTransform = new RotateTransform(i * 30 + 10),
                });
            return symbol;
        }
        if (p.Driver == "codex" && UsageLogo.Of(OfficialLogos.For("chatgpt"), size) is { } logo) return logo;
        string title = p.Name.Trim();
        return Label(p.Driver == "pi" ? "π" : title.Length > 0 ? StringInfo.GetNextTextElement(title) : "·", size * 0.82);
    }

    private void Paint()
    {
        hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
        if (loading)
        {
            items.Children.Clear();
            var wait = Label(Tr("불러오는 중…", "Loading…"), dim: true);
            wait.Margin = new Thickness(10);
            items.Children.Add(wait);
            return;
        }
        var all = MenuCatalog.Providers.Where(x => x.Selectable).ToList();
        bool favorites = instance is null;
        rail.Children.Clear();
        if (!Local)
        {
            rail.Children.Add(Tile(G.StarFill, Tr("즐겨찾기", "Favorites"), () => Browse(null), favorites && !folders));
            rail.Children.Add(new Border { Margin = new Thickness(8, 3, 8, 3), Height = 1, Background = Theme.P.Line });
        }
        foreach (var provider in all)
        {
            var tile = Tile(Logo(provider, 19), provider.Name, () => Browse(provider.Instance), !folders && instance == provider.Instance);
            var cell = new Grid();
            cell.Children.Add(tile);
            int position = all.TakeWhile(p => p != provider).Count(p => p.Driver == provider.Driver);
            if (position > 0)
            {
                var number = Label((position + 1).ToString(CultureInfo.InvariantCulture), 9);
                cell.Children.Add(new Border
                {
                    Child = number,
                    Background = Theme.P.Solid,
                    CornerRadius = new CornerRadius(3),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(0, 0, 5, 3),
                    Padding = new Thickness(2, 0, 2, 0),
                    IsHitTestVisible = false,
                });
            }
            if (!folders && instance == provider.Instance)
                cell.Children.Add(new Border { Width = 3, Height = 21, Background = Theme.P.Accent, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Right });
            rail.Children.Add(cell);
        }

        string q = search.Text.Trim();
        apply.Content = Dirty ? Tile(G.Check, Tr("적용", "Apply"), () => Dismiss()) : null;
        items.Children.Clear();
        shown.Clear();
        rows.Clear();
        bool Match(string title) => title.Contains(q, StringComparison.OrdinalIgnoreCase);
        if (folders)
        {
            foreach (var folder in chats.Projects)
                if (Match(folder.Title) || Match(folder.Root ?? "")) AddProject(folder.Id, folder.Title, folder.Root);
            AddProject(T3Chats.ScratchKey, Tr("폴더 없이", "No folder"), null);
            index = Math.Max(0, rows.FindIndex(x => (string)x.DataContext == (project ?? chats.ProjectKey(thread))));
        }
        else
        {
            shown.AddRange(MenuCatalog.Entries(instance, q, matches));
            var repeated = shown.GroupBy(e => e.Name).Where(group => group.Skip(1).Any()).Select(group => group.Key).ToHashSet();
            foreach (var entry in shown) AddModel(entry, repeated.Contains(entry.Name));
            index = Math.Max(0, shown.FindIndex(x => IdOf(x) == chosen));
        }
        if (rows.Count == 0)
        {
            var empty = Label(q.Length == 0 ? Tr("모델 없음", "No model") : Tr("결과 없음", "No results"), dim: true);
            empty.Margin = new Thickness(10);
            items.Children.Add(empty);
        }
        PaintCursor();
        PaintOptions();
    }

    private void PaintCursor()
    {
        for (int i = 0; i < rows.Count; i++)
            ((SmoothBorder)rows[i]).Background = i == index ? Theme.P.Selected : Brushes.Transparent;
    }

    private void AddModel(Entry item, bool disambiguate)
    {
        int at = rows.Count;
        var row = new DockPanel();
        var logo = Logo(item.Provider, 15);
        logo.Margin = new Thickness(0, 0, 8, 0);
        DockTo(row, logo, Dock.Left);
        if (at < 9)
        {
            var hotkey = new SmoothBorder
            {
                Role = () => Radii.Control(4),
                Child = Label("Ctrl+" + (at + 1).ToString(CultureInfo.InvariantCulture), 10, dim: true),
                Background = Theme.P.Key,
                VerticalAlignment = VerticalAlignment.Center,
                Padding = new Thickness(4, 2, 4, 2),
            };
            DockTo(row, hotkey, Dock.Right);
        }
        if (item.Model.Favorite)
        {
            var star = Theme.Glyph(G.StarFill, 12, Theme.P.TextDim);
            star.Margin = new Thickness(6, 0, 6, 0);
            star.ToolTip = Tr("즐겨찾기", "Favorites");
            DockTo(row, star, Dock.Right);
        }
        if (IdOf(item) == chosen) DockTo(row, Theme.Glyph(G.Check, 11, Theme.P.TextDim), Dock.Right);
        if (disambiguate)
        {
            var account = Label(item.Provider.Name, 10.5, dim: true);
            account.MaxWidth = 64;
            account.Margin = new Thickness(6, 0, 0, 0);
            DockTo(row, account, Dock.Right);
        }
        row.Children.Add(Label(item.Name, 13.5));
        var button = Button(row, item.Provider.Name + " · " + item.Name, () =>
        {
            Select(item);
            Paint();
            Keyboard.Focus(search);
        });
        button.DataContext = IdOf(item);
        button.MouseLeave += (_, _) =>
        {
            if (index == at) button.Background = Theme.P.Selected;
        };
        rows.Add(button);
        items.Children.Add(button);
    }

    private void AddProject(string id, string title, string? root)
    {
        int at = rows.Count;
        var row = new DockPanel();
        var folder = Theme.Glyph(id == T3Chats.ScratchKey ? G.Add : G.Folder, 13, Theme.P.TextDim);
        folder.Margin = new Thickness(0, 0, 8, 0);
        DockTo(row, folder, Dock.Left);
        if (id == (project ?? chats.ProjectKey(thread))) DockTo(row, Theme.Glyph(G.Check, 12, Theme.P.TextDim), Dock.Right);
        row.Children.Add(Label(title));
        var button = Button(row, root is null ? title : title + "\n" + root, () => PickProject(at));
        button.DataContext = id;
        rows.Add(button);
        items.Children.Add(button);
    }
}
