using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// Settings in a window of their own (taskbar, Alt+Tab, resizable): the filter field and the categories on the
/// left, the open category's page on the right, the keys under it.
/// The window draws its own caption on Bloom's glass (DewWindowChrome). In the default style: the window's name over the
/// sidebar and the window buttons (WindowButtons) over the page, at the top right. In 이슬: the window buttons
/// (TrafficLights) over the sidebar, the sidebar on the window's ground with a capsule search field and coloured
/// category tiles, the page on a plate beside it. A switch of style rebuilds this in place.
internal sealed class SettingsWindow : Window
{
    private readonly SettingsView view;
    private readonly TextBox box;
    private readonly TextBlock placeholder, glyph, saved;
    private readonly StackPanel foot;
    private readonly Grid root, main, bar;
    private readonly SmoothBorder field;
    private readonly Border name;
    private readonly RowDefinition band;
    private readonly DewWindowChrome chrome;
    private bool filterQueued; // FilterSoon's build is on its way

    /// 이슬: the caption band (the window buttons' row, down to the search field) and, over the page, the strip left
    /// free of it to drag the window by; the page's title then lines up with the search field.
    private const double DewCaption = 44, DewBand = 24;

    /// The default style's caption band: the window's name over the sidebar, the window buttons over the page (the
    /// glass windows' head, GlassFrame).
    private const double DefaultCaption = GlassFrame.HeadHeight;

    /// The sidebar's width, and in a window narrower than NarrowBelow (the minimum size and a little over).
    private const double SideWidth = 232, SideWidthNarrow = 184, NarrowBelow = 860;

    /// The foot's words and keys, in from the page's edges; the least room between the two.
    private const double FootInset = 16, FootGap = 12;

    /// 이슬: the window buttons' squares, in from the window's corner (the lights' circles 16 and 18 in).
    private static readonly Thickness DewLights = new(12, 14, 0, 10);

    public SettingsWindow(Host host)
    {
        Title = Tr("Bloom 설정", "Bloom Settings");
        Width = 1040;
        Height = 780;
        MinWidth = 700;
        MinHeight = 460;
        WindowStartupLocation = WindowStartupLocation.CenterScreen; // the screen with the mouse
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        Background = Theme.P.Solid;
        Shots.TrackIcon(this);

        root = new Grid { Background = Theme.P.Solid };
        main = new Grid();
        chrome = new DewWindowChrome(this, root, () => UiStyle.Dew ? DewCaption : DefaultCaption) { Page = main };
        var sideColumn = new ColumnDefinition { Width = new GridLength(SideWidth) };
        root.ColumnDefinitions.Add(sideColumn);
        // a narrow window gives the page the room: the list keeps its names whole at the narrower width
        root.SizeChanged += (_, _) => sideColumn.Width = new GridLength(root.ActualWidth < NarrowBelow ? SideWidthNarrow : SideWidth);
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // left: the window's name (default) or the window buttons (이슬), the filter field over the categories
        var side = new Grid();
        side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        side.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        chrome.Lights.Margin = DewLights;
        side.Children.Add(chrome.Lights);
        name = new Border { Height = DefaultCaption, Padding = new Thickness(GlassFrame.NameInset, 0, 0, 0), Child = GlassFrame.Name(G.Settings, Title) };
        side.Children.Add(name);
        bar = new Grid { Margin = new Thickness(10, 0, 0, 0) };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        glyph = Theme.Glyph(G.Search, 14, Theme.P.TextFaint);
        glyph.Margin = new Thickness(0, 0, 8, 0);
        glyph.VerticalAlignment = VerticalAlignment.Center;
        bar.Children.Add(glyph);
        box = new TextBox
        {
            FontFamily = Theme.Sans,
            FontSize = 13,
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
        placeholder = Theme.T(Tr("설정 찾기", "Search settings"), 13, Theme.P.TextFaint);
        placeholder.IsHitTestVisible = false;
        placeholder.VerticalAlignment = VerticalAlignment.Center;
        var boxHost = new Grid();
        boxHost.Children.Add(placeholder);
        boxHost.Children.Add(box);
        Grid.SetColumn(boxHost, 1);
        bar.Children.Add(boxHost);
        field = new SmoothBorder
        {
            Height = 32,
            CornerRadius = Radii.Control(8, 32),
            Background = Theme.P.Well,
            Margin = new Thickness(12, 12, 12, 10),
            Child = bar,
            Cursor = Cursors.IBeam,
        };
        Grid.SetRow(field, 1);
        side.Children.Add(field);

        view = new SettingsView(host) { ClearFilter = () => box.Clear() };
        view.FocusFilter = () =>
        {
            box.Focus();
            Keyboard.Focus(box);
        };
        var navScroll = new ScrollViewer { Content = view.Nav, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Template = Launcher.ThinScroll() };
        Grid.SetRow(navScroll, 2);
        side.Children.Add(navScroll);
        root.Children.Add(side);

        var line = new SmoothBorder { Background = Theme.P.Line };
        Grid.SetColumn(line, 1);
        root.Children.Add(line);

        // right: the caption band (the default style's window buttons; in 이슬 a strip to drag the window by), the page,
        // the keys under it
        band = new RowDefinition { Height = new GridLength(0) };
        main.RowDefinitions.Add(band);
        main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1) });
        main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) });
        chrome.Buttons.HorizontalAlignment = HorizontalAlignment.Right;
        chrome.Buttons.Margin = new Thickness(0, 0, GlassFrame.ButtonsInset, 0);
        main.Children.Add(chrome.Buttons);
        Grid.SetRow(view, 1);
        WindowChrome.SetIsHitTestVisibleInChrome(view, true); // the page takes its clicks under the caption band
        main.Children.Add(view);
        var footLine = new SmoothBorder { Background = Theme.P.Line };
        Grid.SetRow(footLine, 2);
        main.Children.Add(footLine);
        // the left of the foot: a change needs no saving (FootRoom: how it meets the keys in a narrow window)
        saved = Theme.T(Tr("바꾼 값은 바로 들어갑니다", "Changes apply immediately"), 12, Theme.P.TextFaint, Theme.Regular, false);
        saved.Margin = new Thickness(FootInset, 0, 0, 0);
        Grid.SetRow(saved, 3);
        main.Children.Add(saved);
        foot = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, FootInset, 0) };
        void Hint(string label, string keys, bool divider)
        {
            var t = Theme.T(label, 12, Theme.P.TextDim, Theme.Medium, false);
            t.Margin = new Thickness(0, 0, 3, 0);
            foot.Children.Add(t);
            foot.Children.Add(Keys.Caps(keys));
            if (divider) foot.Children.Add(new SmoothBorder { Width = 1, Height = 14, Background = Theme.P.Line, Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center });
        }
        Hint(Tr("분류", "Category"), "Ctrl+Tab", true);
        Hint(Tr("바꾸기", "Change"), "Enter", true);
        Hint(Tr("고르기", "Select"), "←→", true);
        Hint(Tr("닫기", "Close"), "Esc", false);
        Grid.SetRow(foot, 3);
        main.Children.Add(foot);
        foot.SizeChanged += (_, _) => FootRoom();
        Grid.SetColumn(main, 2);
        root.Children.Add(main);
        Content = root;
        Theme.Scaled(this, root); // 설정 > 일반 > 크기
        // a small screen, or a large 크기, still shows the whole window
        Width = System.Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = System.Math.Min(Height, SystemParameters.WorkArea.Height);

        box.TextChanged += (_, _) =>
        {
            placeholder.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            FilterSoon();
        };
        PreviewKeyDown += (_, e) =>
        {
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            // the keys that act on the lines act on those of the filter typed so far
            if (key is Key.Enter or Key.Up or Key.Down or Key.Left or Key.Right or Key.Tab or Key.PageUp or Key.PageDown) FilterNow();
            if (key == Key.Escape)
            {
                if (!view.HandleKey(key)) // an open list closes first
                {
                    if (box.Text.Length > 0) box.Clear();
                    else Close();
                }
                e.Handled = true;
                return;
            }
            if (view.HandleKey(key)) e.Handled = true;
        };
        PreviewMouseDown += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.XButton1 && view.GoUp()) e.Handled = true;
        };
        ApplyStyle();
        chrome.Apply();
        Loaded += (_, _) =>
        {
            box.Focus();
            Keyboard.Focus(box);
        };
        Theme.Changed += OnTheme;
        UiStyle.Changed += OnStyle;
        Closed += (_, _) =>
        {
            filterQueued = false; // a pending filter must not rebuild a closed window
            Theme.Changed -= OnTheme;
            UiStyle.Changed -= OnStyle;
            MemoryTrim.AfterBigWork("settings");
        };
        view.Build("");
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
        Paint();
        view.Build(box.Text);
    }

    /// Another style: the caption, the sidebar's top and the surfaces again, and the page in that style.
    private void OnStyle()
    {
        ApplyStyle();
        view.Build(box.Text);
    }

    /// The parts the style shapes here: the window's name, the search field, the band over the page (the window's
    /// chrome follows the Theme.Changed a switch of style raises first).
    private void ApplyStyle()
    {
        bool dew = UiStyle.Dew;
        name.Visibility = dew ? Visibility.Collapsed : Visibility.Visible;
        band.Height = new GridLength(dew ? DewBand : DefaultCaption);
        field.Height = dew ? 30 : 32;
        field.CornerRadius = Radii.Control(8, field.Height);
        field.Margin = dew ? new Thickness(10, 0, 10, 8) : new Thickness(12, 12, 12, 10);
        bar.Margin = new Thickness(dew ? 12 : 10, 0, 0, 0);
        glyph.FontSize = dew ? 12 : 14;
        box.FontSize = placeholder.FontSize = dew ? 12 : 13;
        FootRoom();
        Paint();
    }

    /// The foot's words in a narrow window, in either style: cut short FootGap before the keys (run under them, the
    /// words and the keys both went unreadable at the smallest size).
    private void FootRoom()
    {
        saved.TextTrimming = TextTrimming.CharacterEllipsis;
        saved.Margin = new Thickness(FootInset, 0, foot.ActualWidth + FootInset + FootGap, 0);
    }

    /// The search field in the theme and style shown: 이슬's raised capsule, or the default well.
    private void Paint()
    {
        bool dew = UiStyle.Dew;
        field.Background = dew ? DewTones.Now.Field : Theme.P.Well;
        field.TopLine = dew ? DewTones.Now.FieldTop : null;
    }

    /// The list again (a connection or the Tool changed state).
    public void Refresh() => view.Build(box.Text);

    /// Back in front: the page follows what moved, but not over a field being typed in (Refresh builds at once).
    public void Reactivated() => view.Redraw();

    public void Filter(string text) => box.Text = text;

    public void Page(string key) => view.GoForQa(key);

    /// Whether the list has that page (SettingsView.Has).
    public bool Has(string key) => view.Has(key);

    internal SettingsView ViewForQa => view;

    public void SelectForQa(int i) => view.SelectForQa(i);

    public void TaskbarForQa(string? selected, string? error) => view.TaskbarForQa(selected, error);

    public void DragHomeForQa(string key, int before) => view.DragHomeForQa(key, before);

    public void GroupForQa(string title) => view.GroupForQa(title);

    public void Capture(string file) => Shots.Save(root, file);

    /// QA: the window's caption (its buttons, the green one's hit test).
    internal DewWindowChrome ChromeForQa => chrome;
}
