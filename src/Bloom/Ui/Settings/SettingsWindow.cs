using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// Settings in a window of their own (taskbar, Alt+Tab, resizable): the filter field, the categories on the left, the
/// open category's head and page beside them, the keys at the foot.
/// The window draws its own caption on Bloom's glass (WindowCaption) and is laid out as the launcher is: the filter line
/// across the top with the window buttons (WindowButtons) at its end, the foot across the bottom.
internal sealed class SettingsWindow : Window
{
    private readonly SettingsView view;
    private readonly TextBox box;
    private readonly TextBlock placeholder;
    private readonly Grid root;
    private readonly ColumnDefinition sideColumn;
    private readonly WindowCaption chrome;
    private bool filterQueued; // FilterSoon's build is on its way
    private bool seen; // its first frame is out

    /// The window as it opens, where the screen has the room.
    private const double DefaultWidth = 1240, DefaultHeight = 796;

    /// The grid's rows: the filter line and the line under it, the page, the foot's line, the foot.
    private const int TopRow = 0, TopLineRow = 1, PageRow = 2, FootLineRow = 3, FootRow = 4;

    /// The grid's columns: the sidebar, the line after it, the page.
    private const int SideColumn = 0, SideLineColumn = 1, PageColumn = 2, AllColumns = 3;

    /// The sidebar's width, and in a window narrower than NarrowBelow (the minimum size and a little over).
    private const double SideWidth = 252, SideWidthNarrow = 184, NarrowBelow = 860;

    /// The filter line: as far as its field reaches at the most (past it the line drags the window), its words' size, and
    /// the window buttons in from the window's edge.
    private const double FilterWide = 560, FilterText = 20, ButtonsInset = 12;

    /// The foot's mark from the window's name after it.
    private const double MarkGap = 10;

    /// `page`: the category it opens on (SettingsView.OpenOn), else the one open last; `filter`: words already in the filter
    /// line. Its page is built once, with both.
    public SettingsWindow(Host host, string? page = null, string? filter = null)
    {
        Title = Tr("Bloom 설정", "Bloom Settings");
        Width = DefaultWidth;
        Height = DefaultHeight;
        MinWidth = 700;
        MinHeight = 460;
        WindowStartupLocation = WindowStartupLocation.CenterScreen; // the screen with the mouse
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        Background = Theme.P.Solid;
        Shots.TrackIcon(this);

        root = new Grid { Background = Theme.P.Solid };
        foreach (var height in new[] { new GridLength(LauncherSpace.Bar), GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, new GridLength(LauncherSpace.Foot) })
            root.RowDefinitions.Add(new RowDefinition { Height = height });
        root.ColumnDefinitions.Add(sideColumn = new ColumnDefinition());
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        root.SizeChanged += (_, _) => SideRoom();

        chrome = new WindowCaption(this, root, () => LauncherSpace.Bar);

        // the filter: the line across the top
        var bar = new Grid();
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        WindowChrome.SetIsHitTestVisibleInChrome(bar, true);
        bar.Background = Brushes.Transparent; // the whole field takes the click
        bar.Cursor = Cursors.IBeam;
        bar.MouseLeftButtonDown += (_, _) => DragByFilter();
        var glyph = Theme.Glyph(G.Search, 18, Theme.P.TextOnFrame);
        glyph.Width = 20;
        glyph.Margin = new Thickness(0, 0, 12, 0);
        glyph.HorizontalAlignment = HorizontalAlignment.Center;
        glyph.VerticalAlignment = VerticalAlignment.Center;
        bar.Children.Add(glyph);
        box = new TextBox
        {
            Text = filter ?? "",
            FontFamily = Theme.Sans,
            FontSize = FilterText,
            Foreground = Theme.P.Text,
            CaretBrush = Theme.P.Accent,
            SelectionBrush = Theme.P.Selection,
            SelectionOpacity = 1,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(0),
            Template = Launcher.BareTextBox(),
        };
        placeholder = Theme.T(Tr("설정 찾기", "Search settings"), FilterText, Theme.P.TextOnFrame);
        System.Windows.Automation.AutomationProperties.SetName(box, placeholder.Text);
        placeholder.IsHitTestVisible = false;
        placeholder.VerticalAlignment = VerticalAlignment.Center;
        var boxHost = new Grid();
        boxHost.Children.Add(placeholder);
        boxHost.Children.Add(box);
        Grid.SetColumn(boxHost, 1);
        bar.Children.Add(boxHost);
        var top = new Grid { Margin = new Thickness(LauncherSpace.Side, 0, ButtonsInset, 0) };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star), MaxWidth = FilterWide });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        chrome.Buttons.Grow();
        chrome.Buttons.HorizontalAlignment = HorizontalAlignment.Right;
        chrome.Buttons.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(chrome.Buttons, 2);
        top.Children.Add(chrome.Buttons);
        top.Children.Add(bar);
        Put(top, SideColumn, AllColumns, TopRow);
        Put(new PartLine(), SideColumn, AllColumns, TopLineRow);

        // the sidebar: the categories
        view = new SettingsView(host) { ClearFilter = () => box.Clear(), FocusFilter = FocusBox };
        Put(view.Nav, SideColumn, 1, PageRow);
        Put(new PartLine(upright: true), SideLineColumn, 1, PageRow);

        // the page: its head, what parts them, what scrolls under it
        var main = new Grid();
        main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        main.Children.Add(view.Head);
        var headLine = new PartLine();
        Grid.SetRow(headLine, 1);
        main.Children.Add(headLine);
        Grid.SetRow(view, 2);
        main.Children.Add(view);
        Put(main, PageColumn, 1, PageRow);

        // the foot: the mark, the window's name, the keys
        Put(new PartLine(), SideColumn, AllColumns, FootLineRow);
        var foot = new Grid { Margin = new Thickness(LauncherSpace.Side, 0, LauncherSpace.Side, 0) };
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        foot.Children.Add(Launcher.FlowerImage(16));
        var name = Theme.T(Title, 13, Theme.P.TextDim);
        name.Margin = new Thickness(MarkGap, 0, 0, 0);
        name.HorizontalAlignment = HorizontalAlignment.Left;
        name.ToolTip = Tr("바꾼 값은 바로 들어갑니다", "Changes apply immediately");
        Grid.SetColumn(name, 1);
        foot.Children.Add(name);
        var hints = new StackPanel { Orientation = Orientation.Horizontal };
        view.ShowKeyHints = show => hints.Visibility = show ? Visibility.Visible : Visibility.Hidden;
        void Hint(string label, string keys)
        {
            var caps = Keys.Caps(keys, KeyTone.Raised);
            caps.Margin = new Thickness(LauncherSpace.HintGap - Keys.Gap, 0, 8, 0);
            hints.Children.Add(caps);
            hints.Children.Add(Theme.T(label, 13, Theme.P.TextDim, ellipsis: false));
        }
        Hint(Tr("분류", "Category"), "Ctrl+Tab");
        Hint(Tr("고르기", "Select"), "Left+Right");
        Hint(Tr("바꾸기", "Change"), "Enter");
        Hint(Tr("닫기", "Close"), "Esc");
        Grid.SetColumn(hints, 2);
        foot.Children.Add(hints);
        Put(foot, SideColumn, AllColumns, FootRow);
        Content = root;
        Theme.Scaled(this, root); // 설정 > 일반 > 크기

        void Hinted() => placeholder.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Hinted();
        box.TextChanged += (_, _) =>
        {
            Hinted();
            FilterSoon();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (Hotkeys.AltGr(Keyboard.Modifiers)) return;
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            // An empty filter still gives Space to the selected line with the Korean IME on.
            // Inside a query it can be the IME's conversion key.
            if (e.Key == Key.ImeProcessed && e.ImeProcessedKey == Key.Space && box.Text.Length == 0 && box.IsKeyboardFocused) key = Key.Space;
            if (key == Key.Space && filterQueued) return; // it goes on with the words being typed
            // the keys that act on the lines act on those of the filter typed so far
            if (key is Key.Enter or Key.Up or Key.Down or Key.Left or Key.Right or Key.Tab or Key.PageUp or Key.PageDown) FilterNow();
            if (key == Key.Escape)
            {
                if (!view.HandleKey(key, e.IsRepeat)) // an open list closes first
                {
                    if (box.Text.Length > 0) box.Clear();
                    else if (!view.GoUp()) Close();
                }
                e.Handled = true;
                return;
            }
            if (view.HandleKey(key, e.IsRepeat)) e.Handled = true;
        };
        PreviewMouseDown += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.XButton1 && view.GoUp()) e.Handled = true;
        };
        SideRoom();
        chrome.Apply();
        BoxHandle.Wire(box, DragByFilter, FocusBox);
        Loaded += (_, _) => FocusBox();
        ContentRendered += (_, _) => seen = true;
        Theme.Changed += OnTheme;
        UiStyle.Changed += OnStyle;
        Closed += (_, _) =>
        {
            filterQueued = false; // a pending filter must not rebuild a closed window
            Theme.Changed -= OnTheme;
            UiStyle.Changed -= OnStyle;
            MemoryTrim.AfterBigWork("settings");
        };
        if (page is not null) view.OpenOn(page);
        view.Build(box.Text);
    }

    /// The filter's lines once the dispatcher has taken in the keys typed meanwhile (Background priority): keys typed
    /// faster than a build make one build, not one each.
    private void FilterSoon()
    {
        if (filterQueued) return;
        filterQueued = true;
        Dispatcher.BeginInvoke(FilterNow, System.Windows.Threading.DispatcherPriority.Background);
    }

    /// The filter's build on its way (FilterSoon), now.
    private void FilterNow()
    {
        if (!filterQueued) return;
        filterQueued = false;
        view.Build(box.Text);
    }

    private void OnTheme()
    {
        chrome.Apply();
        view.Repaint(box.Text);
    }

    /// Another style: the page in that style.
    private void OnStyle() => view.Build(box.Text);

    /// Puts a part of the window into its cells of the grid.
    private void Put(FrameworkElement part, int column, int columns, int row)
    {
        Grid.SetColumn(part, column);
        Grid.SetColumnSpan(part, columns);
        Grid.SetRow(part, row);
        root.Children.Add(part);
    }

    /// The filter line is the window's handle as the launcher's search line is.
    private void DragByFilter()
    {
        chrome.Drag();
        FocusBox();
    }

    private void FocusBox()
    {
        box.Focus();
        Keyboard.Focus(box);
    }

    /// The sidebar's width: a narrow window gives the page the room, and the list keeps its names whole all the same.
    private void SideRoom()
    {
        bool narrow = root.ActualWidth > 0 && root.ActualWidth < NarrowBelow;
        if (narrow && sideNarrow is null && view.NavWhole is var whole) sideNarrow = Math.Clamp(whole, SideWidthNarrow, SideWidth);
        sideColumn.Width = new GridLength(narrow ? sideNarrow!.Value : SideWidth);
    }

    private double? sideNarrow; // for the names of this language, measured once

    /// The list again (a connection or the Tool changed state).
    public void Refresh() => view.Repaint(box.Text);

    /// Back in front: the page follows what moved, but not over a field being typed in (Refresh builds at once). Not as the
    /// window opens, when it was built just before.
    public void Reactivated()
    {
        if (seen) view.Redraw();
    }

    /// A tool's line or a card gave AI chat another AI or account.
    public void ChatMoved() => view.ChatMoved();

    public void Filter(string text) => box.Text = text;

    public void Page(string key) => view.GoForQa(key);

    /// The taskbar page at the group with that 자세히, unfolded (SettingsView.TaskbarFold).
    public void TaskbarFold(string fold)
    {
        box.Clear();
        FilterNow(); // a build on its way would start the page at its top again
        view.TaskbarFold(fold);
    }

    /// Whether the list has that page (SettingsView.Has).
    public bool Has(string key) => view.Has(key);

    internal SettingsView ViewForQa => view;

    public void SelectForQa(int i) => view.SelectForQa(i);

    public void TaskbarForQa(string? selected, string? error) => view.TaskbarForQa(selected, error);

    public void GroupForQa(string title) => view.GroupForQa(title);

    public void Capture(string file) => Shots.Save(root, file);

    /// QA: the window's caption (its buttons, the maximize button's hit test).
    internal WindowCaption ChromeForQa => chrome;
}
