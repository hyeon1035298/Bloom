using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Shell;
using Bloom.Board.App;
using Bloom.Board.Host;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// Minimal 40px top header for BoardWindow: window controls (Dew traffic lights / Default window buttons),
/// outline toggle, inline-editable board title, [보드 | 문서] view switch, undo/redo, markup/share/chat toggles,
/// live participant chips, and the more-actions menu.
internal sealed class BoardHeaderBar : Grid, IStyled, IDisposable
{
    public const double BarHeight = 40;

    private const char ShareGlyph = '\uE72D';
    private const char MoreGlyph = '\uE712';
    private const double PillHeight = 26;

    private readonly BoardUiState state;
    private readonly Action onNewBoard;
    private readonly Action<string> onSwitchBoard;
    private readonly Action onExportPackage;
    private readonly Action onImportPackage;
    private readonly Action onOpenFolder;

    private readonly SmoothBorder outlineButton;
    private readonly TextBlock outlineGlyph;
    private readonly SmoothBorder titleDisplay;
    private readonly TextBlock titleText;
    private readonly SmoothBorder titleEditorWrap;
    private readonly TextBox titleBox;
    private readonly Segmented viewSwitch;
    private readonly SmoothBorder undoButton;
    private readonly SmoothBorder redoButton;

    private readonly StackPanel peerChips = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
    private readonly SmoothBorder markupButton;
    private readonly TextBlock markupGlyph;
    private readonly TextBlock markupLabel;
    private readonly SmoothBorder shareButton;
    private readonly Ellipse shareDot;
    private readonly TextBlock shareGlyph;
    private readonly TextBlock shareLabel;
    private readonly SmoothBorder pendingBadge;
    private readonly TextBlock pendingBadgeText;
    private readonly SmoothBorder chatButton;
    private readonly TextBlock chatGlyph;
    private readonly TextBlock chatLabel;
    private readonly SmoothBorder moreButton;

    private readonly PopupMenu moreMenu = new();
    private readonly PopupMenu switchMenu = new();

    private bool editingTitle;
    private bool disposed;

    public BoardHeaderBar(
        BoardUiState state,
        DewWindowChrome chrome,
        Action onNewBoard,
        Action<string> onSwitchBoard,
        Action onExportPackage,
        Action onImportPackage,
        Action onOpenFolder)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(chrome);
        this.state = state;
        this.onNewBoard = onNewBoard;
        this.onSwitchBoard = onSwitchBoard;
        this.onExportPackage = onExportPackage;
        this.onImportPackage = onImportPackage;
        this.onOpenFolder = onOpenFolder;

        Height = BarHeight;
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // Left group: Dew traffic lights, outline toggle, inline title, [보드 | 문서], undo/redo
        var left = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 8, 0),
        };

        chrome.Lights.VerticalAlignment = VerticalAlignment.Center;
        chrome.Lights.Margin = new Thickness(2, 0, 10, 0);
        left.Children.Add(chrome.Lights);

        outlineGlyph = Theme.Glyph(G.Grip, 12, Theme.P.TextDim);
        outlineButton = MakeIconPill(outlineGlyph, Tr("목차", "Outline"), () => state.SetOutlineOpen(!state.OutlineOpen));
        outlineButton.Margin = new Thickness(0, 0, 6, 0);
        left.Children.Add(outlineButton);

        titleText = Theme.T(DisplayTitle(), 13, Theme.P.Text, Theme.Semi);
        titleText.MaxWidth = 220;
        titleDisplay = new SmoothBorder
        {
            Role = () => Radii.Control(6, PillHeight),
            Height = PillHeight,
            Padding = new Thickness(8, 0, 8, 0),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            ToolTip = Tr("클릭하여 보드 이름 편집", "Click to rename board"),
            Child = titleText,
            VerticalAlignment = VerticalAlignment.Center,
        };
        titleDisplay.MouseEnter += (_, _) => titleDisplay.Background = Theme.P.Hover;
        titleDisplay.MouseLeave += (_, _) => titleDisplay.Background = Brushes.Transparent;
        titleDisplay.MouseLeftButtonUp += (_, e) =>
        {
            BeginTitleEdit();
            e.Handled = true;
        };
        WindowChrome.SetIsHitTestVisibleInChrome(titleDisplay, true);
        left.Children.Add(titleDisplay);

        titleBox = new TextBox
        {
            FontFamily = Theme.Sans,
            FontSize = 13,
            FontWeight = Theme.Semi,
            Foreground = Theme.P.Text,
            CaretBrush = Theme.P.Accent,
            SelectionBrush = Theme.P.Selection,
            SelectionOpacity = 1,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            MinWidth = 110,
            MaxWidth = 220,
            Template = Launcher.BareTextBox(),
        };
        titleBox.KeyDown += OnTitleKeyDown;
        titleBox.LostKeyboardFocus += (_, _) => CommitTitleEdit();
        titleEditorWrap = new SmoothBorder
        {
            Role = () => Radii.Control(6, PillHeight),
            Height = PillHeight,
            Padding = new Thickness(8, 0, 8, 0),
            Background = Theme.P.Well,
            BorderBrush = Theme.P.Accent,
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
            Child = titleBox,
        };
        WindowChrome.SetIsHitTestVisibleInChrome(titleEditorWrap, true);
        left.Children.Add(titleEditorWrap);

        viewSwitch = new Segmented(
            [("board", Tr("보드", "Board")), ("document", Tr("문서", "Document"))],
            state.ViewMode == BoardViewMode.Document ? "document" : "board");
        viewSwitch.Margin = new Thickness(8, 0, 0, 0);
        viewSwitch.Picked += v => state.SetViewMode(v == "document" ? BoardViewMode.Document : BoardViewMode.Board);
        WindowChrome.SetIsHitTestVisibleInChrome(viewSwitch, true);
        left.Children.Add(viewSwitch);

        left.Children.Add(MakeDivider());

        undoButton = MakeIconPill(Theme.Glyph(G.Undo, 11.5, Theme.P.TextDim), Tr("실행 취소 (Ctrl+Z)", "Undo (Ctrl+Z)"), () => state.Undo());
        redoButton = MakeIconPill(Theme.Glyph(G.Redo, 11.5, Theme.P.TextDim), Tr("다시 실행 (Ctrl+Y)", "Redo (Ctrl+Y)"), () => state.Redo());
        redoButton.Margin = new Thickness(2, 0, 0, 0);
        left.Children.Add(undoButton);
        left.Children.Add(redoButton);

        Children.Add(left);

        // Right group: peer chips, markup, share, chat, more, Default window buttons
        var right = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 6, 0),
        };

        right.Children.Add(peerChips);

        markupGlyph = Theme.Glyph(G.View, 12, Theme.P.TextDim);
        markupLabel = Theme.Label(Tr("마크업", "Markup"), 12, Theme.P.Text, Theme.Medium, inBorder: true);
        markupButton = MakeTogglePill(markupGlyph, markupLabel, Tr("마크업 표시 전환", "Toggle markup visibility"),
            () => state.SetShowMarkup(!state.ShowMarkup));
        markupButton.Margin = new Thickness(0, 0, 6, 0);
        right.Children.Add(markupButton);

        shareDot = new Ellipse
        {
            Width = 7,
            Height = 7,
            Fill = Theme.P.Ok,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0),
            Visibility = Visibility.Collapsed,
        };
        shareGlyph = Theme.Glyph(ShareGlyph, 12, Theme.P.TextDim);
        shareGlyph.Margin = new Thickness(0, 0, 5, 0);
        shareLabel = Theme.Label(Tr("공유", "Share"), 12, Theme.P.Text, Theme.Medium, inBorder: true);
        pendingBadgeText = Theme.Label("", 10.5, Theme.P.AccentInk, Theme.Semi, inBorder: true);
        pendingBadge = new SmoothBorder
        {
            Role = () => Radii.Control(8, 16),
            Height = 16,
            MinWidth = 16,
            Padding = new Thickness(5, 0, 5, 0),
            Margin = new Thickness(6, 0, 0, 0),
            Background = Theme.P.Accent,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
            Child = pendingBadgeText,
        };
        var shareRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        shareRow.Children.Add(shareDot);
        shareRow.Children.Add(shareGlyph);
        shareRow.Children.Add(shareLabel);
        shareRow.Children.Add(pendingBadge);
        shareButton = new SmoothBorder
        {
            Role = () => Radii.Control(7, PillHeight),
            Height = PillHeight,
            Padding = new Thickness(10, 0, 10, 0),
            Margin = new Thickness(0, 0, 6, 0),
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = Tr("보드 공유 및 대기실", "Share board & waiting room"),
            Child = shareRow,
        };
        shareButton.MouseEnter += (_, _) => PaintShareButton(hover: true);
        shareButton.MouseLeave += (_, _) => PaintShareButton(hover: false);
        shareButton.MouseLeftButtonUp += (_, e) =>
        {
            state.SetSharePopoverOpen(!state.SharePopoverOpen);
            e.Handled = true;
        };
        WindowChrome.SetIsHitTestVisibleInChrome(shareButton, true);
        right.Children.Add(shareButton);

        chatGlyph = Theme.Glyph(G.Chat, 12, Theme.P.TextDim);
        chatLabel = Theme.Label(Tr("채팅", "Chat"), 12, Theme.P.Text, Theme.Medium, inBorder: true);
        chatButton = MakeTogglePill(chatGlyph, chatLabel, Tr("채팅 패널 열기", "Toggle chat panel"),
            () => state.SetDock(!state.DockOpen || state.DockTab != BoardDockTab.Chat, BoardDockTab.Chat));
        chatButton.Margin = new Thickness(0, 0, 4, 0);
        right.Children.Add(chatButton);

        moreButton = MakeIconPill(Theme.Glyph(MoreGlyph, 12, Theme.P.TextDim), Tr("더보기", "More actions"), OpenMoreMenu);
        moreButton.Margin = new Thickness(0, 0, 4, 0);
        right.Children.Add(moreButton);

        chrome.Buttons.Margin = new Thickness(2, 0, 0, 0);
        right.Children.Add(chrome.Buttons);

        SetColumn(right, 2);
        Children.Add(right);

        state.SnapshotChanged += SyncAll;
        state.UiModeChanged += SyncAll;
        state.Manager.ShareStatusChanged += OnShareStatusChanged;
        state.Manager.SharePeersChanged += OnSharePeersChanged;

        SyncAll();
    }

    public bool HandleKey(Key key)
    {
        if (switchMenu.IsOpen) return switchMenu.HandleKey(key);
        if (moreMenu.IsOpen) return moreMenu.HandleKey(key);
        return false;
    }

    /// Writes a title still being typed (the window closes).
    public void CommitPendingEdit()
    {
        if (!disposed) CommitTitleEdit();
    }

    public void Restyle()
    {
        viewSwitch.Restyle();
        SyncAll();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        moreMenu.Close();
        switchMenu.Close();
        state.SnapshotChanged -= SyncAll;
        state.UiModeChanged -= SyncAll;
        state.Manager.ShareStatusChanged -= OnShareStatusChanged;
        state.Manager.SharePeersChanged -= OnSharePeersChanged;
    }

    private void OnShareStatusChanged(BoardShareStatus status)
    {
        if (disposed || status.BoardId != state.BoardId) return;
        _ = Dispatcher.BeginInvoke(() =>
        {
            if (!disposed) SyncAll();
        });
    }

    private void OnSharePeersChanged(BoardSharePeers peers)
    {
        if (disposed || peers.BoardId != state.BoardId) return;
        _ = Dispatcher.BeginInvoke(() =>
        {
            if (!disposed) SyncAll();
        });
    }

    private void SyncAll()
    {
        if (!editingTitle) titleText.Text = DisplayTitle();

        string wantView = state.ViewMode == BoardViewMode.Document ? "document" : "board";
        if (viewSwitch.Value != wantView) viewSwitch.Set(wantView);

        bool canUndo = state.Session.History.CanUndo;
        bool canRedo = state.Session.History.CanRedo;
        undoButton.Opacity = canUndo ? 1.0 : 0.35;
        undoButton.IsHitTestVisible = canUndo;
        redoButton.Opacity = canRedo ? 1.0 : 0.35;
        redoButton.IsHitTestVisible = canRedo;

        PaintIconActive(outlineButton, outlineGlyph, state.OutlineOpen);
        PaintTogglePill(markupButton, markupGlyph, markupLabel, state.ShowMarkup, hover: false);
        PaintTogglePill(chatButton, chatGlyph, chatLabel, state.DockOpen && state.DockTab == BoardDockTab.Chat, hover: false);
        PaintShareButton(hover: false);
        RebuildPeerChips();
    }

    private string DisplayTitle()
    {
        string raw = state.Doc.Meta.Title?.Trim() ?? "";
        return raw.Length > 0 ? raw : Tr("이름 없는 보드", "Untitled Board");
    }

    private void BeginTitleEdit()
    {
        editingTitle = true;
        titleBox.Text = state.Doc.Meta.Title ?? "";
        titleDisplay.Visibility = Visibility.Collapsed;
        titleEditorWrap.Visibility = Visibility.Visible;
        titleBox.Focus();
        Keyboard.Focus(titleBox);
        titleBox.SelectAll();
    }

    private void OnTitleKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitTitleEdit();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            CancelTitleEdit();
            e.Handled = true;
        }
    }

    private void CommitTitleEdit()
    {
        if (!editingTitle) return;
        editingTitle = false;
        string next = titleBox.Text.Trim();
        titleEditorWrap.Visibility = Visibility.Collapsed;
        titleDisplay.Visibility = Visibility.Visible;
        string current = (state.Doc.Meta.Title ?? "").Trim();
        if (next.Length > 0 && !string.Equals(next, current, StringComparison.Ordinal))
            state.ApplyOps([state.Session.Ops.SetTitle(next)]);
        titleText.Text = DisplayTitle();
    }

    private void CancelTitleEdit()
    {
        if (!editingTitle) return;
        editingTitle = false;
        titleEditorWrap.Visibility = Visibility.Collapsed;
        titleDisplay.Visibility = Visibility.Visible;
        titleText.Text = DisplayTitle();
    }

    private void PaintIconActive(SmoothBorder button, TextBlock glyph, bool active)
    {
        button.Background = active ? Theme.P.Selected : Brushes.Transparent;
        glyph.Foreground = active ? Theme.P.Text : Theme.P.TextDim;
    }

    private void PaintTogglePill(SmoothBorder pill, TextBlock glyph, TextBlock label, bool active, bool hover)
    {
        if (active)
        {
            pill.Background = hover
                ? (UiStyle.Dew ? Theme.P.Dew.CtlHover : Theme.P.BtnHover)
                : (UiStyle.Dew ? Theme.P.Dew.Ctl : Theme.P.Selected);
            pill.BorderBrush = Theme.P.Dark ? Theme.P.CardLine : Theme.P.BtnEdge;
            pill.TopLine = Theme.P.Dark ? Theme.P.Hilite : null;
            glyph.Foreground = Theme.P.Text;
            label.Foreground = Theme.P.Text;
            return;
        }

        pill.Background = hover ? Theme.P.Hover : Brushes.Transparent;
        pill.BorderBrush = Brushes.Transparent;
        pill.TopLine = null;
        glyph.Foreground = Theme.P.TextDim;
        label.Foreground = Theme.P.TextDim;
    }

    private void PaintShareButton(bool hover)
    {
        BoardHostProcess? share = state.Manager.GetShare(state.BoardId);
        bool live = share is { State: BoardShareState.Live or BoardShareState.Starting };
        int pending = share?.Peers.Count(p => p.State == AdmissionState.Pending) ?? 0;

        shareDot.Visibility = live ? Visibility.Visible : Visibility.Collapsed;
        shareGlyph.Visibility = live ? Visibility.Collapsed : Visibility.Visible;
        shareDot.Fill = share?.State == BoardShareState.Starting ? Theme.P.Warn : Theme.P.Ok;

        if (pending > 0)
        {
            pendingBadgeText.Text = pending.ToString();
            pendingBadge.Visibility = Visibility.Visible;
        }
        else
        {
            pendingBadge.Visibility = Visibility.Collapsed;
        }

        bool held = live || state.SharePopoverOpen;
        if (held)
        {
            // Accessible held pill style in both Light and Dark themes (high-contrast text on neutral held surface)
            shareButton.Background = hover
                ? (UiStyle.Dew ? Theme.P.Dew.CtlHover : Theme.P.BtnHover)
                : (Theme.P.Dark
                    ? (UiStyle.Dew ? Theme.P.Dew.Ctl : Theme.P.Btn)
                    : (UiStyle.Dew ? Theme.P.Dew.SegOn : Theme.P.Btn));
            shareButton.BorderBrush = Theme.P.Dark ? Theme.P.CardLine : Theme.P.BtnEdge;
            shareButton.TopLine = Theme.P.Dark ? Theme.P.Hilite : null;
            shareButton.BottomLine = Theme.P.Dark ? null : Theme.P.BtnBottom;
            shareGlyph.Foreground = Theme.P.Text;
            shareLabel.Foreground = Theme.P.Text;
            return;
        }

        shareButton.Background = hover ? Theme.P.Hover : Brushes.Transparent;
        shareButton.BorderBrush = Brushes.Transparent;
        shareButton.TopLine = null;
        shareButton.BottomLine = null;
        shareGlyph.Foreground = Theme.P.TextDim;
        shareLabel.Foreground = Theme.P.TextDim;
    }

    private void RebuildPeerChips()
    {
        peerChips.Children.Clear();
        BoardHostProcess? share = state.Manager.GetShare(state.BoardId);
        if (share is not { IsLive: true })
        {
            peerChips.Visibility = Visibility.Collapsed;
            return;
        }

        var approved = share.Peers.Where(p => p.State == AdmissionState.Approved).ToList();
        if (approved.Count == 0)
        {
            peerChips.Visibility = Visibility.Collapsed;
            return;
        }

        peerChips.Visibility = Visibility.Visible;
        peerChips.Children.Add(MakePeerChip(state.LocalNick, Theme.P.Dark ? Color.FromRgb(0x6D, 0x4C, 0xB3) : Color.FromRgb(0x5B, 0x3D, 0xA1)));

        int shown = Math.Min(3, approved.Count);
        for (int i = 0; i < shown; i++)
        {
            Color bg = Theme.P.Dark ? Color.FromRgb(0x2F, 0x7F, 0xC0) : Color.FromRgb(0x1F, 0x6F, 0xB0);
            peerChips.Children.Add(MakePeerChip(approved[i].Nick, bg));
        }

        if (approved.Count > shown)
        {
            peerChips.Children.Add(MakePeerChip("+" + (approved.Count - shown), Theme.P.Dark ? Color.FromRgb(0x3F, 0x3F, 0x46) : Color.FromRgb(0x52, 0x52, 0x5B)));
        }
    }

    private static SmoothBorder MakePeerChip(string name, Color bg)
    {
        string shortLabel = ShortNick(name);
        var fill = new SolidColorBrush(bg);
        fill.Freeze();
        return new SmoothBorder
        {
            CornerRadius = new CornerRadius(11),
            Height = 22,
            MinWidth = 22,
            Padding = new Thickness(6, 0, 6, 0),
            Margin = new Thickness(0, 0, 3, 0),
            Background = fill,
            ToolTip = name,
            VerticalAlignment = VerticalAlignment.Center,
            Child = Theme.Label(shortLabel, 10.5, Palette.OffWhiteBrush, Theme.Semi, inBorder: true),
        };
    }

    private static string ShortNick(string name)
    {
        string trimmed = (name ?? "").Trim();
        if (trimmed.Length == 0) return "?";
        // two characters as a reader counts them: an emoji is never cut in half
        var info = new StringInfo(trimmed);
        return info.LengthInTextElements <= 2 ? trimmed : info.SubstringByTextElements(0, 2);
    }

    private void OpenMoreMenu()
    {
        var items = new List<ActionItem>
        {
            new() { Glyph = G.Add, Title = Tr("새 보드", "New board"), Run = onNewBoard },
            new() { Glyph = G.Tab, Title = Tr("보드 전환", "Switch board"), Run = OpenSwitchBoardMenu },
            new() { Title = "" },
            new() { Glyph = G.Save, Title = Tr(".bloomboard 내보내기", "Export .bloomboard"), Run = onExportPackage },
            new() { Glyph = G.Import, Title = Tr(".bloomboard 불러오기", "Import .bloomboard"), Run = onImportPackage },
            new() { Title = "" },
            new() { Glyph = G.Folder, Title = Tr("보드 폴더 열기", "Open board folder"), Run = onOpenFolder },
        };
        moreMenu.Open(items, moreButton);
    }

    private void OpenSwitchBoardMenu()
    {
        var boards = state.Manager.List();
        var items = new List<ActionItem>();
        foreach (var entry in boards)
        {
            string id = entry.Id;
            bool current = string.Equals(id, state.BoardId, StringComparison.Ordinal);
            string title = string.IsNullOrWhiteSpace(entry.Title) ? Tr("이름 없는 보드", "Untitled Board") : entry.Title;
            items.Add(new ActionItem
            {
                Glyph = current ? G.Check : G.Page,
                Title = title,
                Run = () =>
                {
                    if (!current) onSwitchBoard(id);
                },
            });
        }

        if (items.Count == 0)
        {
            items.Add(new ActionItem
            {
                Glyph = G.Add,
                Title = Tr("새 보드 만들기", "Create new board"),
                Run = onNewBoard,
            });
        }

        switchMenu.Open(items, moreButton);
    }

    private static SmoothBorder MakeIconPill(TextBlock glyph, string tip, Action click)
    {
        var b = new SmoothBorder
        {
            Role = () => Radii.Control(6, PillHeight),
            Width = PillHeight,
            Height = PillHeight,
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            ToolTip = tip,
            VerticalAlignment = VerticalAlignment.Center,
            Child = glyph,
        };
        b.MouseEnter += (_, _) =>
        {
            if (b.Background == Brushes.Transparent) b.Background = Theme.P.Hover;
        };
        b.MouseLeave += (_, _) =>
        {
            if (b.Background == Theme.P.Hover) b.Background = Brushes.Transparent;
        };
        b.MouseLeftButtonUp += (_, e) =>
        {
            click();
            e.Handled = true;
        };
        WindowChrome.SetIsHitTestVisibleInChrome(b, true);
        return b;
    }

    private SmoothBorder MakeTogglePill(TextBlock glyph, TextBlock label, string tip, Action click)
    {
        glyph.Margin = new Thickness(0, 0, 5, 0);
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(glyph);
        row.Children.Add(label);
        var b = new SmoothBorder
        {
            Role = () => Radii.Control(7, PillHeight),
            Height = PillHeight,
            Padding = new Thickness(9, 0, 10, 0),
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = tip,
            Child = row,
        };
        b.MouseEnter += (_, _) =>
        {
            bool active = ReferenceEquals(b, markupButton)
                ? state.ShowMarkup
                : state.DockOpen && state.DockTab == BoardDockTab.Chat;
            PaintTogglePill(b, glyph, label, active, hover: true);
        };
        b.MouseLeave += (_, _) =>
        {
            bool active = ReferenceEquals(b, markupButton)
                ? state.ShowMarkup
                : state.DockOpen && state.DockTab == BoardDockTab.Chat;
            PaintTogglePill(b, glyph, label, active, hover: false);
        };
        b.MouseLeftButtonUp += (_, e) =>
        {
            click();
            e.Handled = true;
        };
        WindowChrome.SetIsHitTestVisibleInChrome(b, true);
        return b;
    }

    private static SmoothBorder MakeDivider() => new()
    {
        Width = 1,
        Height = 16,
        Background = Theme.P.Line,
        Margin = new Thickness(8, 0, 8, 0),
        VerticalAlignment = VerticalAlignment.Center,
    };
}
