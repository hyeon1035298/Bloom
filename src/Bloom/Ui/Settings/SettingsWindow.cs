using System;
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
/// A wide window keeps its filter in the sidebar. In a compact one the category picker and filter share the caption.
internal sealed class SettingsWindow : Window
{
    private readonly SettingsView view;
    private readonly TextBox box;
    private readonly TextBlock placeholder;
    private readonly Grid root;
    internal AddonSheet? QuickAddon { get; private set; }
    private readonly ColumnDefinition sideColumn;
    private readonly WindowCaption chrome;
    private bool filterQueued; // FilterSoon's build is on its way
    private bool seen; // its first frame is out

    /// The window as it opens, where the screen has the room.
    private const double DefaultWidth = 1240, DefaultHeight = 796;

    private const int CaptionRow = 0, FilterRow = 1, PageRow = 2, FootRow = 3;
    private const int SideColumn = 0, PageColumn = 1;
    private const double SideWidth = 272, NarrowBelow = 872, Inset = 8;
    private const double CaptionHeight = 48, FilterHeight = 32, FilterText = 13;
    private readonly SmoothBorder search;
    private readonly SmoothBorder workspace = new() { IsHitTestVisible = false };
    private readonly SmoothBorder surface;

    /// The line between the categories and a page that reaches the window's edges, and how thick it is.
    private const double PageLine = 1;
    private readonly Border pageDivider = new() { BorderThickness = new Thickness(PageLine, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly FrameworkElement caption;
    private readonly Grid main;
    private readonly FrameworkElement brand;
    private readonly WrapPanel hints;
    private bool typed; // the filter was typed in since the last change of a setting: Ctrl+Z is the words' first
    private bool? compact;

    /// `page`: the category it opens on (SettingsView.OpenOn), else the one open last; `filter`: words already in the filter
    /// line. Its page is built once, with both.
    public SettingsWindow(Host host, string? page = null, string? filter = null)
    {
        Title = Tr("Bloom 설정", "Bloom Settings");
        Width = DefaultWidth;
        Height = DefaultHeight;
        MinWidth = 600;
        MinHeight = 448;
        WindowStartupLocation = WindowStartupLocation.CenterScreen; // the screen with the mouse
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        Background = Theme.P.Solid;
        Shots.TrackIcon(this);

        root = new Grid { Background = Theme.P.Solid };
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(CaptionHeight) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(FilterHeight) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto, MinHeight = 40 });
        root.ColumnDefinitions.Add(sideColumn = new ColumnDefinition());
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        root.SizeChanged += (_, _) => SideRoom();

        chrome = new WindowCaption(this, root, () => CaptionHeight);
        Put(workspace, SideColumn, 2, CaptionRow);
        Grid.SetRowSpan(workspace, FootRow + 1);
        surface = new SmoothBorder
        {
            Role = PageCorners,
            IsHitTestVisible = false,
        };
        Put(surface, PageColumn, 1, CaptionRow);
        Grid.SetRowSpan(surface, FootRow + 1);

        caption = Theme.Label(Tr("설정", "Settings"), TextSize.Row, Theme.P.Text, Theme.Semi, ellipsis: true);
        caption.Margin = new Thickness(16, 0, Inset, 0);
        Put(caption, SideColumn, 1, CaptionRow);
        chrome.Buttons.HorizontalAlignment = HorizontalAlignment.Right;
        chrome.Buttons.Margin = new Thickness(0, 0, 2 * Inset, 0);
        Put(chrome.Buttons, PageColumn, 1, CaptionRow);

        var bar = new Grid();
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        WindowChrome.SetIsHitTestVisibleInChrome(bar, true);
        bar.Background = Brushes.Transparent; // the whole field takes the click
        bar.Cursor = Cursors.IBeam;
        bar.MouseLeftButtonDown += (_, _) => DragByFilter();
        var glyph = Theme.Glyph(G.Search, 13, Theme.P.TextOnFrame);
        glyph.Width = 14;
        glyph.Margin = new Thickness(0, 0, 9, 0);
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
        placeholder = Theme.Label(Tr("설정 찾기", "Search settings"), FilterText, Theme.P.TextOnFrame, Theme.Medium, ellipsis: true);
        System.Windows.Automation.AutomationProperties.SetName(box, placeholder.Text);
        placeholder.IsHitTestVisible = false;
        placeholder.VerticalAlignment = VerticalAlignment.Center;
        var boxHost = new Grid();
        boxHost.Children.Add(placeholder);
        boxHost.Children.Add(box);
        Grid.SetColumn(boxHost, 1);
        bar.Children.Add(boxHost);
        var shortcut = Keys.Caps("Ctrl+F");
        shortcut.IsHitTestVisible = false;
        Grid.SetColumn(shortcut, 2);
        bar.Children.Add(shortcut);
        search = new SmoothBorder
        {
            Child = bar,
            Role = () => Radii.Row,
            Background = Theme.P.Card,
            BorderThickness = new Thickness(1),
            BorderBrush = Theme.P.Line,
            Padding = new Thickness(8, 0, 8, 0),
            Height = FilterHeight,
            VerticalAlignment = VerticalAlignment.Center,
        };
        box.GotKeyboardFocus += (_, _) => search.BorderBrush = Theme.P.EdgeStrong;
        box.LostKeyboardFocus += (_, _) => search.BorderBrush = Theme.P.Line;
        WindowChrome.SetIsHitTestVisibleInChrome(search, true);
        Put(search, SideColumn, 1, FilterRow);

        view = new SettingsView(host) { ClearFilter = () => box.Clear(), FocusFilter = FocusBox };
        Put(view.Nav, SideColumn, 1, PageRow);
        Put(view.Category, SideColumn, 1, CaptionRow);
        WindowChrome.SetIsHitTestVisibleInChrome(view.Category, true);

        main = new Grid();
        main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        main.Children.Add(view.Head);
        Grid.SetRow(view, 1);
        main.Children.Add(view);
        Put(main, PageColumn, 1, FilterRow);
        Grid.SetRowSpan(main, 2);

        var flower = Launcher.MarkImage(18);
        flower.Margin = new Thickness(0, 0, Inset, 0);
        brand = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(16, 0, 0, Inset),
            ToolTip = Tr("바꾼 값은 바로 들어갑니다", "Changes apply immediately"),
            Children = { flower, Theme.Label("Bloom", 13, Theme.P.Text, Theme.Medium) },
        };
        Put(brand, SideColumn, 1, FootRow);
        hints = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        view.ShowKeyHints = show => hints.Visibility = show ? Visibility.Visible : Visibility.Hidden;
        StackPanel Hint(string label, string keys)
        {
            var hint = KeyHint.Make(label, keys);
            hint.Margin = new Thickness(KeyHint.Between, 2, 0, 2);
            hints.Children.Add(hint);
            return hint;
        }
        Hint(Tr("분류", "Category"), "Ctrl+Tab");
        Hint(Tr("고르기", "Select"), "Left+Right");
        Hint(Tr("바꾸기", "Change"), "Enter");
        var undo = Hint(Tr("되돌리기", "Undo"), "Ctrl+Z");
        undo.Visibility = Visibility.Collapsed;
        view.History.Stepped += () =>
        {
            typed = false;
            undo.Visibility = view.History.Any ? Visibility.Visible : Visibility.Collapsed;
        };
        Hint(Tr("닫기", "Close"), "Esc");
        Put(hints, PageColumn, 1, FootRow);
        Content = root;
        Theme.Scaled(this, root); // 설정 > 테마 > 글자와 창 크기

        void Hinted() => shortcut.Visibility = placeholder.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Hinted();
        box.TextChanged += (_, _) =>
        {
            typed = box.Text.Length > 0;
            Hinted();
            FilterSoon();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (Hotkeys.AltGr(Keyboard.Modifiers)) return;
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (QuickAddon is not null)
            {
                if (key == Key.Escape)
                {
                    if (!e.IsRepeat) CloseQuickAddon();
                    e.Handled = true;
                }
                return; // the search and selected directory row must not act behind the sheet
            }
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
            if (key == Key.Z && typed && box.IsKeyboardFocused && Keyboard.Modifiers == ModifierKeys.Control) return; // the words' own undo
            if (view.HandleKey(key, e.IsRepeat)) e.Handled = true;
        };
        PreviewMouseDown += (_, e) =>
        {
            if (e.ChangedButton != MouseButton.XButton1) return;
            if (QuickAddon is not null) { CloseQuickAddon(); e.Handled = true; }
            else if (view.GoUp()) e.Handled = true;
        };
        PreviewGotKeyboardFocus += (_, e) =>
        {
            if (QuickAddon is { } sheet && e.NewFocus is Visual next && !sheet.IsAncestorOf(next))
                e.Handled = true;
        };
        SideRoom();
        chrome.Apply();
        DressPage();
        SourceInitialized += (_, _) => DressPage();
        StateChanged += (_, _) => DressPage(); // square corners while it is maximized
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
        CloseQuickAddon();
        chrome.Apply();
        DressPage();
        view.Repaint(box.Text);
    }

    /// The window's rim is the only line round the page, and nothing here is drawn over it. 기본 and 글래스 lay the page
    /// out to the window's edges, with a line where the categories meet it; Liquid keeps it in from them, with no line of
    /// its own.
    private void DressPage()
    {
        bool zoomed = WindowState == WindowState.Maximized, inset = UiStyle.Liquid;
        SheetPaint.Page(workspace, surface, chrome.Glass);
        SheetPaint.Plane(workspace, chrome.Glass, zoomed);
        var corners = PageCorners();
        surface.Margin = inset ? new Thickness(0, Inset, Inset, Inset) : SheetPaint.Flush(zoomed).Margin;
        surface.CornerRadius = corners;
        pageDivider.BorderBrush = Theme.P.Line;
        pageDivider.CornerRadius = new CornerRadius(corners.TopLeft, 0, 0, corners.BottomLeft);
        pageDivider.Width = corners.TopLeft + PageLine;
        surface.Child = inset ? null : pageDivider;
    }

    /// The page's corners: its own where it lies in from the window's edges, else those of a page laid out to them.
    private CornerRadius PageCorners() => UiStyle.Liquid ? Radii.Card : SheetPaint.Flush(WindowState == WindowState.Maximized).Corners;

    /// Another style: the page in that style.
    private void OnStyle()
    {
        CloseQuickAddon();
        DressPage();
        view.Build(box.Text);
    }

    internal void PresentQuickAddon(AddonSheet sheet)
    {
        if (QuickAddon is not null) return;
        QuickAddon = sheet;
        Grid.SetRowSpan(sheet, root.RowDefinitions.Count);
        Grid.SetColumnSpan(sheet, root.ColumnDefinitions.Count);
        Panel.SetZIndex(sheet, 100);
        root.Children.Add(sheet);
        sheet.Enter();
        if (IsActive) sheet.CloseButton.Focus();
    }

    internal void CloseQuickAddon()
    {
        if (QuickAddon is not { } sheet) return;
        QuickAddon = null;
        root.Children.Remove(sheet);
        if (IsActive && (!sheet.Source.IsVisible || !sheet.Source.Focus())) FocusBox();
    }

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

    /// Layout only: resizing must not rebuild an editor or forget the current query or selection.
    private void SideRoom()
    {
        bool narrow = (root.ActualWidth > 0 ? root.ActualWidth : Width / Theme.Scale) < NarrowBelow;
        if (compact == narrow) return;
        compact = narrow;
        if ((narrow ? (UIElement)view.Nav : view.Category).IsKeyboardFocusWithin) FocusBox();
        sideColumn.Width = narrow ? GridLength.Auto : new GridLength(SideWidth);
        root.RowDefinitions[FilterRow].Height = new GridLength(narrow ? 0 : FilterHeight);
        workspace.Visibility = surface.Visibility = caption.Visibility = brand.Visibility = view.Nav.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
        view.Category.Visibility = narrow ? Visibility.Visible : Visibility.Collapsed;
        Grid.SetColumn(search, narrow ? PageColumn : SideColumn);
        Grid.SetRow(search, narrow ? CaptionRow : FilterRow);
        search.Margin = narrow ? new Thickness(8, 0, 3 * WindowButtons.Wide + 24, 0) : new Thickness(10, 0, 8, 0);
        Grid.SetColumn(main, narrow ? SideColumn : PageColumn);
        Grid.SetColumnSpan(main, narrow ? 2 : 1);
        main.Margin = new Thickness(0, 0, narrow ? 0 : Inset, 0);
        Grid.SetColumn(hints, narrow ? SideColumn : PageColumn);
        Grid.SetColumnSpan(hints, narrow ? 2 : 1);
        hints.Margin = new Thickness(0, 0, 16, narrow ? 0 : Inset);
        view.Compact(narrow);
    }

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
