using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using Bloom.Ai;
using Bloom.App;
using Bloom.Core;
using Bloom.Native;
using Bloom.Search;

namespace Bloom.Ui;

/// The launcher: one search line, a list of sections, a footer with the primary action and the
/// action panel (Ctrl+K). Root, file search, browser, AI threads, chat and settings are views of
/// the same window. Opening and list navigation are never animated (100+ times a day).
internal sealed partial class Launcher : Window, IChatHost
{
    private readonly Host host;
    private Engine Engine => host.Engine;

    // chrome
    private readonly SmoothBorder frame;
    private readonly Grid layout;
    private readonly ContentControl lead = new() { Width = LeadWidth, Height = LeadWidth, Margin = new Thickness(0, 0, LeadGap, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly SmoothBorder chip = new();
    private readonly TextBlock chipText;
    private readonly TextBox lineBox;
    private readonly TextBlock lineHint;
    private TextBox box;
    private TextBlock placeholder;
    private readonly StackPanel hint = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly WorkLine work = new();

    // body: what the view shows (`content`), on a card where the style has one, and what comes over it
    private readonly Grid body = new(), content = new();
    private readonly ContentCard contentCard = new(new Thickness(HomePlate.Edge, HomePlate.Ends, HomePlate.Edge, HomePlate.Ends),
        past: HomePlate.Beside, toSides: true);
    private readonly ScrollViewer scroll;
    private readonly EdgeFade listFade;
    private readonly StackPanel list = new() { Margin = new Thickness(0, LauncherSpace.ListTop, 0, LauncherSpace.ListBottom) };
    private readonly ChatView chat;
    private readonly PreviewPane preview = new() { Visibility = Visibility.Collapsed };
    private readonly MonthView month = new() { Visibility = Visibility.Collapsed, BorderBrush = Theme.P.Line, BorderThickness = new Thickness(0, 0, 1, 0) };
    private DateTime calDay = DateTime.Today;
    private string fileKind = "all"; // file search: Engine.FileKinds
    private readonly SmoothBorder previewFrame;
    private string? previewId;
    private FormSpec? form;
    private string? groupId; // Mode.Group: which favorites folder
    private readonly ActionPanel actions;
    private readonly ToastCard toast = new() { Margin = new Thickness(24, 0, 24, 12) }; // as wide as the body allows, whatever its size

    // footer
    private readonly TextBlock footContext;
    private readonly Grid footActions = new();
    private readonly HeadEnd footRight = new() { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };

    // state
    public Mode Mode { get; private set; } = Mode.Root;
    private List<Section> sections = new();
    private readonly List<Row> rows = new();
    private int sel = -1;
    private int version;
    private bool suppressText;
    private ChatThread? thread;
    private (string title, string url, string text)? attachment;
    private string? attachedImage; // Bloom Lens: the picture the next message takes along

    public string? AttachedImage => attachedImage;
    private readonly DispatcherTimer debounce = new() { Interval = TimeSpan.FromMilliseconds(70) };
    private readonly DispatcherTimer chatTick = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private bool chatDirty;
    public bool Capturing;
    public bool AllowClose;

    public Launcher(Host host)
    {
        this.host = host;
        Title = "Bloom";
        Width = Settings.Current.Width;
        Height = Settings.Current.Height;
        MinWidth = LauncherSize.MinWidth;
        MinHeight = LauncherSize.MinHeight;
        WindowStyle = WindowStyle.SingleBorderWindow;
        ResizeMode = ResizeMode.CanResize; // by its edges and corners (Launcher.Size.cs)
        ShowInTaskbar = false;
        Topmost = true;
        Background = Brushes.Transparent;
        WindowStartupLocation = WindowStartupLocation.Manual;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 0, GlassFrameThickness = new Thickness(-1), ResizeBorderThickness = new Thickness(ResizeEdge), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });

        layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(BarHeight) });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(RuleHeight) });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(RuleHeight) });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(FootHeight) });
        frame = new SmoothBorder { Child = workspace };
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        Content = frame;
        Theme.Scaled(this, frame);
        Theme.ScaleChanged += (_, s) =>
        {
            FitBodyBars();
            if (!IsShowing) return;
            PlaceOn(OwnMonitor(), true);
            host.Tools.Layout();
            ShowToast(Tr($"크기 {s * 100:0}%", $"Size {s * 100:0}%"));
        };

        // ── search line ──
        var barHandle = HandleUnder(); // the row's side margins drag too
        layout.Children.Add(barHandle);
        MakeHandle(barHandle);
        bar.Background = Brushes.Transparent;
        MakeHandle(bar);
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.Children.Add(lead);
        chipText = Theme.Label("", ModeChipText, Theme.P.Text, inBorder: true);
        chip.Child = chipText;
        chip.Height = ModeChipHeight;
        chip.Padding = new Thickness(ModeChipPad, 0, ModeChipPad, 0);
        chip.Role = () => Radii.Control(chip.Height);
        chip.Background = Theme.P.Tile;
        chip.Margin = new Thickness(0, 0, LeadGap, 0);
        chip.VerticalAlignment = VerticalAlignment.Center;
        chip.Visibility = Visibility.Collapsed;
        Grid.SetColumn(chip, 1);
        bar.Children.Add(chip);
        box = lineBox = new TextBox
        {
            FontFamily = Theme.Sans,
            FontSize = BoxText,
            Foreground = Theme.P.Text,
            CaretBrush = Theme.P.Accent,
            SelectionBrush = Theme.P.Selection,
            SelectionOpacity = 1,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(0),
            Margin = new Thickness(-2, 0, 0, 1),
        };
        box.Resources[SystemParameters.VerticalScrollBarWidthKey] = 0.0;
        DataObject.AddPastingHandler(box, OnBoxPaste);
        box.Template = BareTextBox();
        InputMethod.SetPreferredImeState(box, InputMethodState.DoNotCare);
        placeholder = lineHint = Theme.T("", BoxText, Theme.P.TextOnFrame);
        placeholder.IsHitTestVisible = false;
        placeholder.Margin = new Thickness(0, 0, 0, 1);
        var boxHost = new Grid();
        boxHost.Children.Add(placeholder);
        boxHost.Children.Add(box);
        Grid.SetColumn(boxHost, 2);
        bar.Children.Add(boxHost);
        Grid.SetColumn(hint, 3);
        bar.Children.Add(hint);
        // the bar's right end (CornerButtons): 도구 붙이기 outside the quick AI (Ctrl+J's menu), in it 📎 and the way to the
        // AI chat window, ⚙ 설정, and 📌 only while the launcher is pinned (Ctrl+P), a click lets it go
        toolsButton = BarButton(ToolHead.Dock, Tr("도구 붙이기 (Ctrl+J)", "Dock Tool (Ctrl+J)"), () => OpenToolsAt(toolsButton));
        corner.Children.Add(toolsButton);
        attachButton = BarButton(G.Attach, Tr("파일과 사진 첨부 (Ctrl+O, 붙여넣기나 끌어 놓기도 됩니다)", "Attach files or images (Ctrl+O, paste, or drag and drop)"), PickFiles);
        attachButton.Visibility = Visibility.Collapsed;
        corner.Children.Add(attachButton);
        windowButton = BarButton(WindowGlyph, WindowTip, () =>
        {
            if (Mode == Mode.Chat) OpenInWindow();
            else MoveToWindow();
        });
        windowButton.Visibility = Visibility.Collapsed;
        corner.Children.Add(windowButton);
        corner.Children.Add(BarButton(G.Settings, Tr("설정 (Ctrl+,)", "Settings (Ctrl+,)"), host.OpenSettings));
        pinButton = BarButton('', Tr("맨 위에 고정 (Ctrl+P). 다른 창을 눌러도 맨 위에 머뭅니다. 검색줄이나 아래 바를 끌어 옮기고, Ctrl을 누른 채 오른쪽 클릭하면 제자리로 돌아갑니다.", "Pin on top (Ctrl+P). Stays above other windows. Drag the search bar or bottom bar to move, Ctrl+right-click to put it back."), () => SetPinned(!Pinned));
        pinButton.Visibility = Visibility.Collapsed;
        corner.Children.Add(pinButton);
        cornerPiece.Child = corner;
        Grid.SetColumn(cornerPiece, 4);
        bar.Children.Add(cornerPiece);
        bar.SizeChanged += (_, e) =>
        {
            if (e.WidthChanged) FitField();
        };
        layout.Children.Add(bar);

        searchLine.Children.Add(searchRule);
        searchLine.Children.Add(work);
        Grid.SetRow(searchLine, 1);
        layout.Children.Add(searchLine);

        // ── body ──
        body.SizeChanged += (_, e) => drawer?.Row.FitHeight(e.NewSize.Height);
        scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, CanContentScroll = false };
        scroll.Template = BodyScroll;
        scroll.ScrollChanged += (_, e) => { if (e.OriginalSource == scroll) CheckStripLabel(); };
        scroll.Content = new MotionStrip { Child = list }; // its margin is the drawer's room (Launcher.HomeDrawer.cs), the list's own the view's
        listFade = new EdgeFade(scroll);
        // file search and clipboard history split: the list on the left, the preview on the right
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0) });
        content.Children.Add(ListArea());
        // the calendar: the month on the left, the picked day's list on the right
        content.Children.Add(month);
        month.DayClicked = d => CalendarGo(d);
        month.MonthStepped = n => CalendarGo(calDay.AddMonths(n));
        month.TodayClicked = () => CalendarGo(DateTime.Today);
        preview.Primary = () => RunShown(null);
        preview.Step = RunShown;
        (preview.Pressed, preview.MenuAsked) = (RunInside, MenuInside);
        previews.Children.Add(preview);
        previewFrame = new SmoothBorder { Child = previews, BorderBrush = Theme.P.Line, Visibility = Visibility.Collapsed };
        Grid.SetColumn(previewFrame, 1);
        content.Children.Add(previewFrame);
        chat = new ChatView(host, this) { Visibility = Visibility.Collapsed, EmptyFoot = NewChatFoot };
        Grid.SetColumnSpan(chat, 2);
        content.Children.Add(chat);
        Grid.SetColumnSpan(hostedArea, 2);
        content.Children.Add(hostedArea);
        contentCard.Child = content;
        body.Children.Add(contentCard);
        WirePast(); // the earlier conversations' tab, over the chat and under the menus
        actions = new ActionPanel(this) { Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 12, 10) };
        body.Children.Add(actions);
        WireActions();
        body.Children.Add(toast);
        Grid.SetRow(body, 2);
        layout.Children.Add(body);

        footLine.Children.Add(footRule);
        Grid.SetRow(footLine, 3);
        layout.Children.Add(footLine);
        // the mark, the context (trimmed to the room the hints on the right leave) and the hints
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var footStart = new StackPanel { Orientation = Orientation.Horizontal, Children = { footMark, shelfHost } };
        foot.Children.Add(footStart);
        footContext = Theme.T("Bloom", 13, Theme.P.TextDim);
        Grid.SetColumn(footContext, 1);
        foot.Children.Add(footContext);
        Grid.SetColumn(footActions, 2);
        footRight.SetResourceReference(VisibilityProperty, ActionPanel.ResultHints);
        footActions.Children.Add(footRight);
        foot.Children.Add(footActions);
        // an Auto column would let the hints go on past the window's side: told their room, the least of them give way
        void FitFooter() => footRight.MaxWidth = Math.Max(0, foot.ActualWidth - footStart.ActualWidth - footContext.Margin.Left);
        foot.SizeChanged += (_, _) => FitFooter();
        footStart.SizeChanged += (_, _) => FitFooter();
        Grid.SetRow(foot, 4);
        layout.Children.Add(foot);
        // the footer and the search line are the handles (Launcher.Move.cs)
        foot.Background = Brushes.Transparent;
        MakeHandle(foot);
        WireWorkspace();
        LayFrame();
        BoxHandle.Wire(box, DragLauncher, FocusBox);
        WireBack();
        LocationChanged += (_, _) =>
        {
            if (IsShowing && !sizing && !showingGroup) host.Tools.Layout(); // LauncherShown cloaks the tools before laying them out
        };
        WireSizing();
        WireHomeGrid();
        PreviewMouseMove += HomePointed;
        WireHomeRoom();
        WireResultPreview();

        WireAttachments();
        box.TextChanged += BoxChanged;
        box.PreviewKeyDown += OnBoxKey;
        PreviewKeyDown += OnKey;
        PreviewKeyUp += (_, e) =>
        {
            if (IsAlt(e.Key == Key.System ? e.SystemKey : e.Key)) ShowNumbers(false);
        };
        Deactivated += (_, _) =>
        {
            ShowNumbers(false);
            OnDeactivated();
        };
        // with tools beside it, the launcher keeps the group's active look while the focus moves into one (ToolDock);
        // hooked after WindowChrome's (set above), so it is asked first
        SourceInitialized += (_, _) => HwndSource.FromHwnd(Handle)?.AddHook((IntPtr hwnd, int msg, IntPtr wParam, IntPtr _, ref bool handled) =>
        {
            if (host.Tools?.KeepLook(hwnd, msg, wParam) is not { } kept) return IntPtr.Zero; // the dock comes after the window
            handled = true;
            return kept;
        });
        IsVisibleChanged += (_, e) =>
        {
            if (paintingHome) return;
            MarkStartTurn();
            host.SyncAlarm();
            if (e.NewValue is false)
            {
                homeGrid.Glides = false;
                withoutFocus?.Stop();
                host.Ahead.Launcher(false);
                if (Mode == Mode.Root) recall.Finish();
                if (Mode == Mode.Root) Engine.LeaveRoot();
                if (Mode == Mode.Winget) Engine.LeaveWinget();
                if (Mode == Mode.Captures) LeaveCaptures();
                ShowPreview(null);
            }
            else if (Split) ShowPreview(Selected);
        };
        Activated += (_, _) =>
        {
            if (paintingHome) return;
            withoutFocus?.Stop();
            Topmost = true;
            host.Tools.SetTopmost(true); // the group comes forward together
            host.Tools.FocusMoved(); // and looks active together
            host.Ahead.Launcher(true); // a pinned launcher clicked again (GroupLeft let it down)
            if (!boxOnReturn) return;
            boxOnReturn = false;
            int mine = openings;
            Dispatcher.BeginInvoke(() =>
            {
                if (mine == openings && IsShowing && IsActive) FocusBox();
            }, DispatcherPriority.Input); // after the window has taken the keyboard itself
        };
        debounce.Tick += (_, _) =>
        {
            debounce.Stop();
            // one Everything question at a time, as when it held the UI thread: on a busy PC a question per key queued
            // up behind each other until the last one ran out of time; the newest text goes once this one is answered
            if (slowBusy) slowAgain = true;
            else _ = Slow();
        };
        chatTick.Tick += (_, _) =>
        {
            if (!chatDirty || thread is null) return;
            chatDirty = false;
            chat.Update(thread);
            UpdateChrome();
        };
        Theme.Changed += ApplyTheme;
        GptCatalog.Updated += CatalogUpdated;
        ClaudeCatalog.Updated += CatalogUpdated;
        Engine.PathReady += PathReady;
        Closed += (_, _) =>
        {
            CancelOpening();
            CancelHomeFrame();
            panel?.Leave();
            LetGoHosted();
            if (Mode == Mode.Notes) LeaveNotes();
            Engine.PathReady -= PathReady;
            GptCatalog.Updated -= CatalogUpdated;
            ClaudeCatalog.Updated -= CatalogUpdated;
            Engine.ClosePathLookup();
            DisposePreview();
        };
        // Alt+F4 hides the launcher; only Quit really closes it
        Closing += (_, e) =>
        {
            if (AllowClose) return;
            e.Cancel = true;
            Dismiss();
        };
        SourceInitialized += (_, _) =>
        {
            ListenForStart();
            Glass.ToolWindow(this);
            ApplyTheme();
        };
        SetMode(Mode.Root);
    }

    // ── helpers for building the chrome ─────────────────────────────────────────────────────────
    public static ControlTemplate BareTextBox() => Bare(typeof(TextBox));

    /// A multi-line editor, its padding inside the thumb rather than round it.
    public static ControlTemplate ScrollTextBox()
    {
        var t = BareTextBox();
        t.VisualTree.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
        t.VisualTree.SetValue(Control.TemplateProperty, ThinScroll());
        return t;
    }

    /// A box to type into (`box`: a TextBox or a PasswordBox) that is nothing but its text.
    public static ControlTemplate Bare(Type box)
    {
        var t = new ControlTemplate(box);
        var host = new FrameworkElementFactory(typeof(ScrollViewer)) { Name = "PART_ContentHost" };
        host.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
        host.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
        host.SetValue(FrameworkElement.FocusVisualStyleProperty, null);
        t.VisualTree = host;
        return t;
    }

    /// A scroll viewer with a thin thumb over the content (no track, no arrows); the thumb takes the mouse before a
    /// window's resize edge under it.
    private static ControlTemplate? thinScroll;

    public static ControlTemplate ThinScroll() => thinScroll ??= MakeThinScroll(Theme.ScrollRoom);

    // A distinct key keeps nested lists on the ordinary margin even inside the launcher's scroll viewer.
    private static readonly object BodyBarRoom = new();
    private static readonly ControlTemplate BodyScroll = MakeThinScroll(BodyBarRoom);

    private static ControlTemplate MakeThinScroll(object room)
    {
        var grid = new FrameworkElementFactory(typeof(Grid));
        var content = new FrameworkElementFactory(typeof(ScrollContentPresenter), "PART_ScrollContentPresenter");
        content.SetValue(ScrollContentPresenter.CanContentScrollProperty, new TemplateBindingExtension(ScrollViewer.CanContentScrollProperty));
        content.SetValue(MarginProperty, new TemplateBindingExtension(PaddingProperty));
        grid.AppendChild(content);
        var bar = new FrameworkElementFactory(typeof(ScrollBar), "PART_VerticalScrollBar");
        bar.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Right);
        bar.SetValue(WidthProperty, ThinTrack.Reach);
        bar.SetValue(MinWidthProperty, 0.0);
        bar.SetResourceReference(MarginProperty, room);
        bar.SetValue(CursorProperty, Cursors.Arrow);
        bar.SetValue(WindowChrome.IsHitTestVisibleInChromeProperty, true);
        bar.SetValue(ScrollBar.MaximumProperty, new TemplateBindingExtension(ScrollViewer.ScrollableHeightProperty));
        bar.SetValue(ScrollBar.ViewportSizeProperty, new TemplateBindingExtension(ScrollViewer.ViewportHeightProperty));
        bar.SetBinding(ScrollBar.ValueProperty, new Binding(nameof(ScrollViewer.VerticalOffset)) { Mode = BindingMode.OneWay, RelativeSource = RelativeSource.TemplatedParent });
        bar.SetValue(VisibilityProperty, new TemplateBindingExtension(ScrollViewer.ComputedVerticalScrollBarVisibilityProperty));
        var track = new FrameworkElementFactory(typeof(ThinTrack), "PART_Track");
        track.SetValue(Track.IsDirectionReversedProperty, true);
        bar.SetValue(Control.TemplateProperty, new ControlTemplate(typeof(ScrollBar)) { VisualTree = track });
        grid.AppendChild(bar);
        return new ControlTemplate(typeof(ScrollViewer)) { VisualTree = grid };
    }

    // the search line: the lead icon's box and the room after it (after the view's chip too), that chip, what is typed,
    // the buttons at the end and their icons
    private const double LeadWidth = 20, LeadGap = 12, ModeChipHeight = 26, ModeChipPad = 9, ModeChipText = 13, BoxText = 20, BarButtonSize = 32, BarGlyph = 16;

    /// Bloom's mark on its tile.
    public static Image MarkImage(int size) => MarkImage(size, px => Theme.MarkVisual(px));

    /// The mark's flower alone, filling its box: small, on the window itself (the footer).
    public static Image FlowerImage(int size) => MarkImage(size, Theme.FlowerVisual);

    private static Image MarkImage(int size, Func<double, DrawingVisual> draw)
    {
        int px = size * 3;
        var img = new Image { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        void Paint()
        {
            var rtb = new RenderTargetBitmap(px, px, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(draw(px));
            rtb.Freeze();
            img.Source = rtb;
        }
        Paint();
        // the mark wears the accent: repaint when it changes (while the picture is on screen)
        img.Loaded += (_, _) =>
        {
            Theme.Changed += Paint;
            Paint();
        };
        img.Unloaded += (_, _) => Theme.Changed -= Paint;
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        return img;
    }

    private void ApplyTheme()
    {
        if (paintingHome) CancelHomeFrame();
        if (!IsShowing) ForgetHiddenFrame();
        bool dressed = laid != UiStyle.Key; // the style changed (Theme.Changed comes with it)
        DropEditLayer(); // drawn in the old colours, and over the old style's blocks: UpdateChrome makes another
        var (chosen, amongIcons) = (Selected?.Id, inStrip);
        DropDrawer(); // made again with its pictures as the home is drawn
        panel?.Dress();
        filled = null;
        if (dressed)
        {
            LayFrame();
            if (InComposer) SizeQuickInput();
            previewId = null; // its parts are the other style's: built again though the row is the same
            chat.ShowPending(attachedFiles, Unattach);
        }
        PaintGlass();
        home = null; // drawn in the old colours
        ClosePast(now: true);
        past.Repaint();
        if (Mode == Mode.Chat && thread is not null) chat.Show(thread);
        else if (Mode == Mode.Board) board?.Restyle();
        else if (!dressed)
        {
            if (hosted is null) Render(sections, Selected?.Id, convert: IsShowing && homeGrid.Sheet is { Live: true });
        }
        else if (IsShowing || Capturing)
        {
            // what a view holds and where its parts stand is the style's: its columns laid out and its list built for this one
            SetTopArea(Mode);
            SetColumns();
            string? gone = Selected is null ? chosen : null;
            inStrip = amongIcons;
            if (Mode == Mode.Files) Render(sections, chosen); // rows made here alone: Everything isn't asked again
            else Refresh(true, gone);
        }
        // hidden, nothing is asked of the PC or the player for it: opening builds the view (Summon)
        RebuildChrome();
        if (insightsPage is { } page)
        {
            insightClock = null;
            page.Content = NewInsights();
        }
    }

    // ── show / hide ─────────────────────────────────────────────────────────────────────────────
    public IntPtr Handle => new WindowInteropHelper(this).Handle;

    /// While an opening waits to be on screen: the rows after the first ones wait in afterReveal (Render). openings
    /// counts them: a hidden and reopened launcher's earlier reveal, still on its way, leaves the new opening alone.
    private bool opening;
    private PressElsewhere? withoutFocus;
    private Action? afterReveal;
    private int openings;

    /// `display` = a fixed monitor (1-based) for recordings and QA (--display=N); otherwise the one under the cursor.
    /// `into` = the view a view's own key opens (Host.SummonInto), Chat = the caller shows a conversation itself.
    public void Summon(int? display = null, Mode? into = null, string text = "")
    {
        CancelHomeFrame();
        if (IsShowing && IsActive)
        {
            Dismiss();
            return;
        }
        List<IntPtr>? revealed = null;
        int mine = openings;
        if (!IsShowing)
        {
            SummonTrace.Begin();
            host.Ahead.Launcher(true);
            opening = true;
            mine = ++openings;
            try
            {
                revealed = ShowGroup(display, into, text);
            }
            catch
            {
                if (mine == openings)
                {
                    if (IsShowing) Dismiss();
                    else CancelOpening();
                }
                throw;
            }
            if (mine != openings || !IsShowing) return;
        }
        // a QA run's openings (`--qa-summon`) leave the user's own work in front: Unattended holds both
        Unattended.Activate(this);
        Win32.ForceForeground(Handle);
        FocusBox();
        // Windows can refuse activation, so no Deactivated will come on the next outside click.
        // Only watch that case, until the window gets focus or hides.
        if (!IsActive && !Capturing && !Unattended.On && IsShowing)
            (withoutFocus ??= new PressElsewhere(GroupLeft)).Start();
        if (revealed is null || mine != openings || !IsShowing) return;
        SummonTrace.Mark("focus");
        RevealGroup(revealed, mine);
    }

    /// `keepEdit`: it hides for a window of Windows' alone and comes back after it, so an edited home stays edited.
    public void Dismiss(bool keepEdit = false)
    {
        if (!IsShowing) return;
        EmptyHand();
        CloseBlockMenu();
        ClosePickers();
        actions.Close();
        ClosePast(now: true);
        SetPinned(false);
        hiddenHome = !opening && Mode == Mode.Root && box.Text.Length == 0 && !HomeEditing && !showInsights && home is not null
            ? (renderVersion, Settings.Version) : null;
        Hide();
        CancelOpening();
        SetInsights(false);
        if (hiddenHome is null) Glass.ForgetFrame(Handle);
        else
        {
            ChooseNoRow();
            foreach (var row in rows) row.ForgetHover();
            foreach (var (icons, _) in strips) icons.Reuse(icons.Items);
        }
        if (!HideBoard()) DropResults();
        // nothing is drawn while hidden: a streamed answer's updates and the working line's sweep wait for the next
        // opening (ResumeChat; any other view is built anew)
        chatTick.Stop();
        work.Working = false;
        if (thread is not null) host.Chats.CancelPreStart(thread); // an unsent process goes with the view
        CloseForm();
        LetGoHosted();
        host.Tools.LauncherHidden();
        if (!keepEdit) EndHiddenEdit();
        ShowPreview(null); // a playing preview stops with the window
        MemoryTrim.AfterLauncher();
    }

    private void OnDeactivated()
    {
        if (!Capturing && IsShowing) actions.Close(); // a press in another window is one outside it too
        CheckGroupFocus();
    }

    /// Windows moves the focus before delivering the press. A detached tool handles that
    /// press itself, when it can distinguish using the tool from dragging or attaching it.
    public void CheckGroupFocus()
    {
        host.Tools.FocusMoved();
        if (Capturing || !IsShowing) return;
        int mine = openings;
        Dispatcher.BeginInvoke(() =>
        {
            if (mine != openings || !IsShowing || IsActive) return;
            if (host.Tools.HasFocus(Win32.GetForegroundWindow())) return;
            GroupLeft();
        }, DispatcherPriority.Input);
    }

    /// The focus went outside the launcher and its attached tools: a pinned launcher stays on top, its tools with it;
    /// otherwise everything hides, a conversation too (the Win key opens it again where it was). A dialog of the
    /// launcher's own (Ctrl+O, 저장…) keeps it.
    public void GroupLeft()
    {
        if (Win32.GetWindow(Win32.GetForegroundWindow(), 4 /* GW_OWNER */) == Handle) return;
        if (Pinned)
        {
            // it may stay for hours behind the user's work: Bloom's own background work (a Space scan) goes back behind
            // theirs too, until it is clicked again (Activated)
            host.Ahead.Launcher(false);
            return;
        }
        Dismiss();
    }

    /// 📌: stays on top of other windows when something else takes the focus (Ctrl+P, 더보기 in the AI chat); the bar's
    /// button shows it and lets it go. Esc still hides the launcher, and hiding lets the pin go.
    public bool Pinned { get; private set; }

    private readonly SmoothBorder pinButton, attachButton, windowButton, toolsButton;

    public void SetPinned(bool on)
    {
        if (Pinned == on) return;
        Pinned = on;
        var g = (TextBlock)pinButton.Child;
        g.Text = on ? "" : "";
        PaintBarButton(pinButton, false);
        CornerButtons();
        if (HasToolHeading) UpdateToolHeading();
        board?.DressHead();
        FitChoices();
    }

    /// A button at the search line's end, `lit` under the pointer: nothing under it at rest. 📌 while pinned is lit
    /// whatever the pointer does.
    private void PaintBarButton(SmoothBorder b, bool lit)
    {
        var p = Theme.P;
        if (b == pinButton) ((TextBlock)b.Child).Foreground = !Pinned ? p.TextDim : p.Accent;
        if (b == pinButton && Pinned) b.Background = p.AccentSoft;
        else b.Background = lit ? p.Hover : Brushes.Transparent;
    }

    // During a resize the row can remeasure without updating the enclosing plate's auto column.
    private void ShowCornerAction(FrameworkElement button, bool show)
    {
        var next = show ? Visibility.Visible : Visibility.Collapsed;
        if (button.Visibility == next) return;
        button.Visibility = next;
        cornerPiece.InvalidateMeasure();
    }

    /// 창으로 열기, on the bar and in a tool's heading.
    private const char WindowGlyph = '\uE740';
    private static string WindowTip => Tr("창으로 열기 (Ctrl+Shift+O)", "Open in a Window (Ctrl+Shift+O)");

    /// The bar's right end for the view: 도구 붙이기, or where the view can go on in a window of its own the way there; in the
    /// AI chat 📎 too; 📌 while pinned. While the home is edited there are none: the columns and 되돌리기 stand there.
    private void CornerButtons()
    {
        bool chatMode = Mode == Mode.Chat;
        cornerPiece.Visibility = HasToolHeading || EditsInside || EditShelf ? Visibility.Collapsed : Visibility.Visible;
        ShowCornerAction(attachButton, chatMode && !InComposer);
        bool windowed = chatMode || View(Mode).Window is not null;
        ShowCornerAction(windowButton, windowed);
        ShowCornerAction(toolsButton, !windowed && CanDockTools);
        ShowCornerAction(pinButton, Pinned);
        FitField();
    }

    /// The 도구 menu (Ctrl+J, the bar button): each tool opens beside the launcher, or closes; asked again while it is
    /// open, the menu closes.
    public void OpenTools() => OpenToolsAt(null);

    private bool CanDockTools => panel is null && (Features.On("notes") || Features.On("player"));

    private InvokeBorder DockToolsButton()
    {
        InvokeBorder? button = null;
        button = WorkspaceButton(ToolHead.Dock, Tr("도구 붙이기", "Dock Tools"), () => OpenToolsAt(button));
        return button;
    }

    private void OpenToolsAt(FrameworkElement? button)
    {
        if (!CanDockTools) return;
        if (actions.IsOpen && actions.Heading == Tr("도구", "Tools"))
        {
            actions.Close();
            return;
        }
        var items = ToolDock.Kinds.Where(k => Features.On(k.key == "player" ? "player" : "notes")).Select(k => new ActionItem
        {
            Title = k.name,
            Glyph = k.glyph,
            On = host.Tools.IsOpen(k.key),
            StayOpen = true,
            Run = () => host.Tools.Toggle(k.key),
        }).ToList();
        var (anchor, viewport) = DockToolsArea(button);
        actions.Open(Tr("도구", "Tools"), items, anchor: anchor, viewport: viewport);
    }

    private SmoothBorder BarButton(char glyph, string tip, Action click)
    {
        var b = new InvokeBorder(click) { Width = BarButtonSize, Height = BarButtonSize, Role = () => Radii.Control(BarButtonSize), Look = x => PaintBarButton(x, false), Cursor = Cursors.Hand, ToolTip = tip, Child = Theme.Glyph(glyph, BarGlyph, Theme.P.TextDim) };
        b.TakeKeyboard();
        b.MouseEnter += (_, _) => PaintBarButton(b, true);
        b.MouseLeave += (_, _) => PaintBarButton(b, false);
        b.MouseLeftButtonUp += (_, e) =>
        {
            click();
            e.Handled = true;
        };
        return b;
    }

    public void FocusBox()
    {
        if (editor is not null && form is not null)
        {
            if (!editor.IsKeyboardFocusWithin) editor.FocusField(form.Step);
            return;
        }
        if (Mode == Mode.Board)
        {
            board?.FocusBoard();
            return;
        }
        if (View(Mode).NoLine)
        {
            hosted?.FocusFirst();
            return;
        }
        box.Focus();
        Keyboard.Focus(box);
    }

    /// Where the launcher was dragged to (physical pixels), kept until Bloom restarts or a handle is double-clicked;
    /// Place uses it only while the mouse is on its monitor.
    private Win32.POINT? movedTo;

    /// A click on something in `root` that takes clicks itself (a hand cursor on it or above it).
    internal static bool OnButton(DependencyObject? d, DependencyObject root) =>
        Up(d).TakeWhile(x => x != root).Any(x => x is FrameworkElement { Cursor: { } c } && c == Cursors.Hand);

    /// `d` and what it is in, up to the window (a text run by its logical parent).
    internal static IEnumerable<DependencyObject> Up(DependencyObject? d)
    {
        for (; d is not null; d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            yield return d;
    }

    private static IntPtr TargetMonitor(int? display)
    {
        if (display is { } d)
        {
            var mons = Monitors();
            return d - 1 < mons.Count && d >= 1 ? mons[d - 1] : mons.FirstOrDefault();
        }
        return CursorMonitor();
    }

    /// Where it was dragged to, while that is on the monitor under the mouse; else centred on the monitor under the
    /// mouse, a little above the middle (the spot is kept for when the mouse is back on its monitor). Its size is the
    /// kept one at Bloom's scale, no larger than that monitor's work area.
    public void Place(int? displayIndex = null) => PlaceOn(TargetMonitor(displayIndex), displayIndex is null, true);

    private void PlaceOn(IntPtr mon, bool remember, bool summon = false)
    {
        refitDue = false;
        // The hidden window can still have the DPI of the monitor it last opened on.
        if (ScreenOf(mon) is not var (work, scale) || work.Right <= work.Left || work.Bottom <= work.Top) return;
        Win32.POINT? spot = remember && movedTo is { } at
            && Win32.MonitorFromPoint(new Win32.POINT { X = at.X + 40, Y = at.Y + 20 }, 0 /* MONITOR_DEFAULTTONULL */) == mon ? at : null;
        var (x, y, w, h) = LauncherSize.Place(Settings.Current.Width, Settings.Current.Height, scale, work, spot);
        double dpi = scale / Theme.Scale;
        var hwnd = Handle;
        if (hwnd == IntPtr.Zero) hwnd = new WindowInteropHelper(this).EnsureHandle();
        placing = new(x, y, w, h);
        try
        {
            // A smaller remote desktop may not have room for the usual minimum. Restore it on a larger one.
            MinWidth = Math.Min(LauncherSize.MinWidth * Theme.Scale, Math.Floor((work.Right - work.Left) / dpi));
            MinHeight = Math.Min(LauncherSize.MinHeight * Theme.Scale, Math.Floor((work.Bottom - work.Top) / dpi));
            Win32.SetWindowPos(hwnd, Win32.HWND_TOPMOST, x, y, w, h, Win32.SWP_NOACTIVATE | (summon ? 0 : Win32.SWP_NOZORDER));
        }
        finally
        {
            placing = null;
        }
        KeepRoom();
    }

    /// Monitors with the primary first (so --display=2 is the other one, as in the docks' QA flags).
    public static List<IntPtr> Monitors()
    {
        var mons = new List<IntPtr>();
        int primary = 0;
        Win32.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr m, IntPtr hdc, ref Win32.RECT r, IntPtr data) =>
        {
            // Put the primary display first, preserving enumeration order within both groups.
            var info = new Win32.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Win32.MONITORINFO>() };
            if (Win32.GetMonitorInfo(m, ref info) && (info.dwFlags & 1) != 0) mons.Insert(primary++, m);
            else mons.Add(m);
            return true;
        }, IntPtr.Zero);
        return mons;
    }

    /// Build the window off-screen now; its first home can follow when startup is idle.
    public void Prewarm()
    {
        if (openings != 0 || IsVisible) return;
        Left = -32000;
        Top = -32000;
        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        if (Win32.MonitorFromWindow(hwnd, 0) != IntPtr.Zero) return;
        try
        {
            ShowHiddenFrame();
            if (paintingHome) UpdateLayout();
        }
        finally
        {
            CancelHomeFrame();
        }
    }

    /// QA: a toast that stays, for a picture, until HideToast.
    public void HoldToast(string text) => toast.Hold(text);

    /// QA: a held toast taken off.
    public void HideToast() => toast.TakeOff();

    public void ShowToast(string text) => toast.Say(text);

    // ── QA hooks (Captures) ─────────────────────────────────────────────────────────────────────
    public void MoveForQa(int delta) => Move(delta);

    /// The list row `index` dragged `dy` down (RowReorder); with `drop`, released there.
    public void DragRowForQa(int index, double dy, bool drop) => RowReorder.DragForQa(rows[index], dy, drop, RefreshTo);

    public FavStrip? StripForQa => strip;

    public void FormNextForQa() => FormNext();

    public void SetTextForQa(string text)
    {
        if (editor is not null)
        {
            editor.SetTextForQa(text);
            return;
        }
        box.Text = text;
        box.CaretIndex = text.Length;
    }

    public void Capture(string file) => Shots.Save(frame, file);

    /// QA: what a group picture draws of the launcher.
    public FrameworkElement FrameForQa => frame;
}
