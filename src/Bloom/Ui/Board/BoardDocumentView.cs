using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// Hybrid [보드 | 문서] 3-column document view:
/// Left (210px): board outline tree (Overview + Markdown cards grouped by Frame + [+ 새 마크다운 카드]).
/// Center (*): Bloom's MdPane editing OverviewMarkdown or the selected Markdown card, with safe DocFile disk sync.
/// Right (200px): compact "보드에서의 위치" minimap highlighting the active card; clicking jumps back to Board view.
internal sealed class BoardDocumentView : Grid, IStyled, IDisposable
{
    private const double TreeWidth = 210;
    private const double MinimapWidth = 200;

    private readonly BoardUiState state;
    private readonly StackPanel treeList = new() { Margin = new Thickness(6, 6, 6, 8) };
    private readonly SmoothBorder newCardButton;
    private readonly TextBlock newCardLabel;

    private readonly Grid editorColumn = new();
    private readonly TextBlock overviewTitleLabel;
    private readonly SmoothBorder cardTitleWrap;
    private readonly TextBox cardTitleBox;
    private readonly SmoothBorder leaseChip;
    private readonly TextBlock leaseChipText;
    private readonly Border modeSlot = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly SmoothBorder jumpToBoardButton;
    private readonly TextBlock jumpToBoardLabel;

    private readonly SmoothBorder syncBar;
    private readonly TextBlock syncStatusText;
    private readonly SmoothBorder syncReloadBtn;
    private readonly SmoothBorder syncForceSaveBtn;

    private readonly SmoothBorder leaseWarning;
    private readonly TextBlock leaseWarningText;

    private readonly Border paneHost = new();
    private readonly BoardMinimapCanvas minimap;
    private readonly Saver saver;
    private readonly BoardHostLease hostLease;

    private MdPane pane;
    private string? activeItemId;
    // the card the title box stands for and the title it was given: only what was typed over it is written, to that card
    private string? titleItemId;
    private string titleShown = "";
    private DocFile? linkedFile;
    private string? linkedPath;
    private bool diskConflict;
    private bool loading;
    private bool dirty;
    private bool disposed;

    public BoardDocumentView(BoardUiState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        this.state = state;
        hostLease = new BoardHostLease(state);

        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(TreeWidth) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(MinimapWidth) });

        // Left column: Outline tree + [+ 새 마크다운 카드]
        var leftGrid = new Grid();
        leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        leftGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var leftHead = Theme.T(Tr("문서 목차", "Document outline"), 12, Theme.P.TextFaint, Theme.Semi, false);
        leftHead.Margin = new Thickness(12, 12, 12, 6);
        leftGrid.Children.Add(leftHead);

        var treeScroll = ToolUi.Scroll(treeList);
        SetRow(treeScroll, 1);
        leftGrid.Children.Add(treeScroll);

        newCardLabel = Theme.Label(Tr("+ 새 마크다운 카드", "+ New markdown card"), 12, Theme.P.Text, Theme.Medium, inBorder: true);
        newCardButton = ButtonLook.Apply(new SmoothBorder
        {
            Role = () => Radii.Control(8, 30),
            Height = 30,
            Margin = new Thickness(8, 6, 8, 10),
            Padding = new Thickness(10, 0, 10, 0),
            Cursor = Cursors.Hand,
            Child = newCardLabel,
        });
        newCardButton.MouseLeftButtonUp += (_, e) =>
        {
            CreateNewMarkdownCard();
            e.Handled = true;
        };
        SetRow(newCardButton, 2);
        leftGrid.Children.Add(newCardButton);
        Children.Add(leftGrid);

        var leftLine = new SmoothBorder { Background = Theme.P.Line };
        SetColumn(leftLine, 1);
        Children.Add(leftLine);

        // Center column: Title/toolbar bar, optional guest-editing warning and external .md sync bar, MdPane
        editorColumn.RowDefinitions.Add(new RowDefinition { Height = new GridLength(42) });
        editorColumn.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1) });
        editorColumn.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        editorColumn.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var topBar = new DockPanel { Margin = new Thickness(14, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };

        var rightTools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        leaseChipText = Theme.Label("", 11, Theme.P.Text, Theme.Medium, inBorder: true);
        leaseChip = new SmoothBorder
        {
            Role = () => Radii.Control(6, 22),
            Height = 22,
            Padding = new Thickness(8, 0, 8, 0),
            Margin = new Thickness(0, 0, 8, 0),
            Background = Theme.P.AccentSoft,
            Visibility = Visibility.Collapsed,
            Child = leaseChipText,
        };
        rightTools.Children.Add(leaseChip);

        modeSlot.Margin = new Thickness(0, 0, 6, 0);
        rightTools.Children.Add(modeSlot);

        jumpToBoardLabel = Theme.Label(Tr("보드에서 보기", "Show on board"), 11.5, Theme.P.TextDim, Theme.Medium, inBorder: true);
        jumpToBoardButton = new SmoothBorder
        {
            Role = () => Radii.Control(6, 26),
            Height = 26,
            Padding = new Thickness(9, 0, 9, 0),
            Background = Brushes.Transparent,
            BorderBrush = Theme.P.CardLine,
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
            Child = jumpToBoardLabel,
        };
        jumpToBoardButton.MouseEnter += (_, _) =>
        {
            jumpToBoardButton.Background = Theme.P.Hover;
            jumpToBoardLabel.Foreground = Theme.P.Text;
        };
        jumpToBoardButton.MouseLeave += (_, _) =>
        {
            jumpToBoardButton.Background = Brushes.Transparent;
            jumpToBoardLabel.Foreground = Theme.P.TextDim;
        };
        jumpToBoardButton.MouseLeftButtonUp += (_, e) =>
        {
            JumpToBoard(activeItemId);
            e.Handled = true;
        };
        rightTools.Children.Add(jumpToBoardButton);

        DockPanel.SetDock(rightTools, Dock.Right);
        topBar.Children.Add(rightTools);

        overviewTitleLabel = Theme.T(Tr("개요 문서", "Overview document"), 14, Theme.P.Text, Theme.Semi);
        overviewTitleLabel.VerticalAlignment = VerticalAlignment.Center;

        cardTitleBox = new TextBox
        {
            FontFamily = Theme.Sans,
            FontSize = 14,
            FontWeight = Theme.Semi,
            Foreground = Theme.P.Text,
            CaretBrush = Theme.P.Accent,
            SelectionBrush = Theme.P.Selection,
            SelectionOpacity = 1,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            Template = Launcher.BareTextBox(),
        };
        cardTitleBox.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            CommitCardTitle();
            pane?.KeyTarget.Focus();
            e.Handled = true;
        };
        cardTitleBox.LostKeyboardFocus += (_, _) => CommitCardTitle();

        cardTitleWrap = new SmoothBorder
        {
            Role = () => Radii.Control(6, 28),
            Height = 28,
            Padding = new Thickness(6, 0, 8, 0),
            Background = Brushes.Transparent,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
            Child = cardTitleBox,
        };
        cardTitleWrap.MouseEnter += (_, _) => cardTitleWrap.Background = Theme.P.Hover;
        cardTitleWrap.MouseLeave += (_, _) => cardTitleWrap.Background = Brushes.Transparent;
        cardTitleWrap.MouseLeftButtonDown += (_, _) => cardTitleBox.Focus();

        var titleHost = new Grid { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        titleHost.Children.Add(overviewTitleLabel);
        titleHost.Children.Add(cardTitleWrap);
        topBar.Children.Add(titleHost);

        editorColumn.Children.Add(topBar);

        var topLine = new SmoothBorder { Background = Theme.P.Line };
        SetRow(topLine, 1);
        editorColumn.Children.Add(topLine);

        // External .md disk sync bar
        syncStatusText = Theme.T("", 12, Theme.P.TextDim, Theme.Medium);
        syncReloadBtn = ToolUi.TextButton(Tr("다시 읽기", "Reload"), ReloadFromLinkedFile);
        syncReloadBtn.Margin = new Thickness(8, 0, 0, 0);
        syncReloadBtn.Visibility = Visibility.Collapsed;
        syncForceSaveBtn = ToolUi.TextButton(Tr("디스크 덮어쓰기", "Overwrite disk"), () => SaveToLinkedFile(force: true));
        syncForceSaveBtn.Margin = new Thickness(6, 0, 0, 0);
        syncForceSaveBtn.Visibility = Visibility.Collapsed;

        var syncRow = new DockPanel();
        var syncIcon = Theme.Glyph(G.Link, 12, Theme.P.Accent);
        syncIcon.Margin = new Thickness(0, 0, 8, 0);
        syncIcon.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(syncIcon, Dock.Left);
        syncRow.Children.Add(syncIcon);

        var syncActions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        syncActions.Children.Add(syncReloadBtn);
        syncActions.Children.Add(syncForceSaveBtn);
        DockPanel.SetDock(syncActions, Dock.Right);
        syncRow.Children.Add(syncActions);
        syncRow.Children.Add(syncStatusText);

        syncBar = new SmoothBorder
        {
            Role = () => Radii.Card(8),
            Background = Theme.P.Card,
            BorderBrush = Theme.P.CardLine,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 6, 8, 6),
            Margin = new Thickness(12, 8, 12, 2),
            Visibility = Visibility.Collapsed,
            Child = syncRow,
        };

        // a guest holds this card: said above the editor, which stays usable
        leaseWarningText = Theme.T("", 12, Theme.P.Text, Theme.Medium, false);
        leaseWarningText.TextWrapping = TextWrapping.Wrap;
        var warnDot = new SmoothBorder
        {
            Width = 8,
            Height = 8,
            CornerRadius = new CornerRadius(4),
            Background = Theme.P.Warn,
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var warnRow = new DockPanel();
        DockPanel.SetDock(warnDot, Dock.Left);
        warnRow.Children.Add(warnDot);
        warnRow.Children.Add(leaseWarningText);
        leaseWarning = new SmoothBorder
        {
            Role = () => Radii.Card(8),
            Background = Theme.P.Card,
            BorderBrush = Theme.P.Warn,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 7, 10, 7),
            Margin = new Thickness(12, 8, 12, 2),
            Visibility = Visibility.Collapsed,
            Child = warnRow,
        };

        var notices = new StackPanel();
        notices.Children.Add(leaseWarning);
        notices.Children.Add(syncBar);
        SetRow(notices, 2);
        editorColumn.Children.Add(notices);

        SetRow(paneHost, 3);
        editorColumn.Children.Add(paneHost);

        SetColumn(editorColumn, 2);
        Children.Add(editorColumn);

        var rightLine = new SmoothBorder { Background = Theme.P.Line };
        SetColumn(rightLine, 3);
        Children.Add(rightLine);

        // Right column: Compact "보드에서의 위치" minimap
        var rightGrid = new Grid();
        rightGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        rightGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var mapHead = Theme.T(Tr("보드에서의 위치", "Position on board"), 12, Theme.P.TextFaint, Theme.Semi, false);
        mapHead.Margin = new Thickness(12, 12, 12, 8);
        rightGrid.Children.Add(mapHead);

        minimap = new BoardMinimapCanvas(state, JumpToBoard)
        {
            Margin = new Thickness(10, 0, 10, 8),
        };
        SetRow(minimap, 1);
        rightGrid.Children.Add(minimap);

        var mapHint = Theme.T(Tr("클릭하면 보드 위치로 이동합니다.", "Click to jump to board position."), 11, Theme.P.TextFaint, Theme.Regular, false);
        mapHint.TextWrapping = TextWrapping.Wrap;
        mapHint.Margin = new Thickness(12, 4, 12, 12);
        SetRow(mapHint, 2);
        rightGrid.Children.Add(mapHint);

        SetColumn(rightGrid, 4);
        Children.Add(rightGrid);

        saver = Saver.ForUi(CaptureCommit, 350);
        pane = BuildPane(state.Doc.Meta.OverviewMarkdown ?? "", state.BoardDir);
        MountPane(pane);

        state.SnapshotChanged += OnSnapshotChanged;
        state.SelectionChanged += OnSelectionChanged;

        RebuildTree();
        SyncHeaderAndLease();
        minimap.SetActive(null);
    }

    public void FocusMarkdownItem(string itemId)
    {
        if (disposed) return;
        CommitCardTitle();
        FlushPending();

        if (string.IsNullOrEmpty(itemId))
        {
            LoadTarget(null);
            return;
        }

        BoardItem? item = state.FindLiveItem(itemId);
        if (item is { Kind: BoardItemKind.Markdown })
        {
            LoadTarget(item.Id);
            return;
        }

        LoadTarget(null);
    }

    public void Restyle()
    {
        newCardButton.Restyle();
        RebuildTree();
        minimap.InvalidateVisual();
    }

    /// Writes what was typed and not saved yet (the view is left, the window closes).
    public void CommitPending()
    {
        if (disposed) return;
        CommitCardTitle();
        FlushPending();
        hostLease.Release();
    }

    /// A lease ran out or changed without the board changing.
    public void RefreshLease()
    {
        if (!disposed) SyncHeaderAndLease();
    }

    public void Dispose()
    {
        if (disposed) return;
        CommitPending(); // before `disposed`, which stops every write
        disposed = true;
        saver.Dispose();
        DetachLinkedFile();
        state.SnapshotChanged -= OnSnapshotChanged;
        state.SelectionChanged -= OnSelectionChanged;
    }

    private MdPane BuildPane(string text, string? baseDir)
    {
        var p = new MdPane(text, startInView: false, baseDir, readOnly: false, document: true)
        {
            OpenLink = url => FollowDocumentLink(url, baseDir),
        };
        p.Edited += OnPaneEdited;
        return p;
    }

    private void FollowDocumentLink(string url, string? baseDir)
    {
        if (!MayFollow(url, baseDir, state.BoardDir))
        {
            Log.Write("board: refused a document link");
            ((IComposerHost)pane).ShowToast(Tr("웹 주소와 이 보드의 파일 링크만 열 수 있습니다", "Only web addresses and this board's file links can be opened"));
            return;
        }
        DocWindow.FollowLink(url, baseDir, pane);
    }

    /// A board's text can come from a guest, so a link in it goes to the web (http, https) or to a file on this PC named
    /// relatively or kept in the board's or document's folder. A path on another computer is refused without looking at
    /// it (Windows would sign in there with the user's account), and so is every other address.
    private static bool MayFollow(string url, string? baseDir, string boardDir)
    {
        string href = url.Trim();
        if (href.Length == 0 || href[0] == '#') return true; // goes nowhere
        var (kind, target) = DocLink.Resolve(href, baseDir);
        if (kind == DocLink.Kind.Web)
            return href.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || href.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        if (kind == DocLink.Kind.None || DocLink.IsNetwork(target)) return false;
        return !Uri.TryCreate(href, UriKind.Absolute, out _) || IsInside(target, boardDir) || IsInside(target, baseDir);
    }

    private static bool IsInside(string path, string? folder)
    {
        if (string.IsNullOrEmpty(folder)) return false;
        try
        {
            string root = Path.GetFullPath(folder).TrimEnd('\\') + "\\";
            return Path.GetFullPath(path).StartsWith(root, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    private void MountPane(MdPane next)
    {
        if (pane is not null && !ReferenceEquals(pane, next)) pane.Edited -= OnPaneEdited;
        pane = next;
        paneHost.Child = next;
        modeSlot.Child = next.ToggleButton;
    }

    private void LoadTarget(string? itemId)
    {
        loading = true;
        try
        {
            if (itemId != activeItemId) hostLease.Release();
            activeItemId = itemId;
            dirty = false;
            diskConflict = false;
            DetachLinkedFile();

            string text;
            string? baseDir = state.BoardDir;
            string? diskPath = null;

            if (activeItemId is null)
            {
                text = state.Doc.Meta.OverviewMarkdown ?? "";
            }
            else if (state.FindLiveItem(activeItemId) is { Kind: BoardItemKind.Markdown, Markdown: { } md })
            {
                text = md.Text ?? "";
                diskPath = md.LinkedMdPath;
                // never a folder on another computer: the document's pictures and links would start there
                if (!string.IsNullOrWhiteSpace(diskPath) && !DocLink.IsNetwork(diskPath) && Path.GetDirectoryName(diskPath) is { Length: > 0 } dir)
                    baseDir = dir;
            }
            else
            {
                activeItemId = null;
                text = state.Doc.Meta.OverviewMarkdown ?? "";
            }

            bool wasView = pane.InView;
            MdPane next = BuildPane(text, baseDir);
            next.InView = wasView;
            MountPane(next);

            AttachLinkedFile(diskPath);
            SyncHeaderAndLease();
            RebuildTree();
            minimap.SetActive(activeItemId);
        }
        finally
        {
            loading = false;
        }
    }

    private void OnPaneEdited()
    {
        if (loading || disposed) return;
        dirty = true;
        saver.Touch();
        if (activeItemId is { } id)
            hostLease.Hold(id, () => !disposed && activeItemId == id && IsVisible && pane.IsKeyboardFocusWithin);
    }

    private void FlushPending()
    {
        if (dirty) saver.Flush();
    }

    private Action CaptureCommit()
    {
        if (!dirty || disposed) return () => { };
        dirty = false;
        string? targetId = activeItemId;
        string text = pane.Text;
        DocFile? fileToWrite = diskConflict ? null : linkedFile;

        if (targetId is null)
        {
            if (!string.Equals(state.Doc.Meta.OverviewMarkdown ?? "", text, StringComparison.Ordinal))
                state.ApplyOps([state.Session.Ops.SetOverview(text)]);
        }
        else if (state.FindLiveItem(targetId) is { Kind: BoardItemKind.Markdown, Markdown: { } md })
        {
            if (!string.Equals(md.Text ?? "", text, StringComparison.Ordinal))
                state.ApplyOps([state.Session.Ops.SetField(targetId, "markdown.text", text)]);
        }

        if (fileToWrite is null) return () => { };

        return () =>
        {
            var (result, reason) = fileToWrite.Save(text, force: false);
            _ = Dispatcher.BeginInvoke(() => HandleDiskSaveResult(result, reason));
        };
    }

    private void CommitCardTitle()
    {
        if (loading || disposed || titleItemId is not { } id) return;
        string next = cardTitleBox.Text.Trim();
        if (string.Equals(next, titleShown.Trim(), StringComparison.Ordinal)) return;
        titleShown = next;
        if (state.FindLiveItem(id) is not { Kind: BoardItemKind.Markdown, Markdown: { } md }) return;
        if (string.Equals(next, md.Title ?? "", StringComparison.Ordinal)) return;
        state.ApplyOps([state.Session.Ops.SetField(id, "markdown.title", next)]);
        RebuildTree();
    }

    private void OnSnapshotChanged()
    {
        if (disposed) return;

        if (activeItemId is not null && state.FindLiveItem(activeItemId) is null)
        {
            LoadTarget(null);
            return;
        }

        if (!dirty)
        {
            string latest = activeItemId is null
                ? state.Doc.Meta.OverviewMarkdown ?? ""
                : state.FindLiveItem(activeItemId)?.Markdown?.Text ?? "";
            if (!string.Equals(pane.Text, latest, StringComparison.Ordinal))
            {
                loading = true;
                try
                {
                    pane.Text = latest;
                }
                finally
                {
                    loading = false;
                }
            }
        }

        SyncHeaderAndLease();
        RebuildTree();
        minimap.InvalidateVisual();
    }

    private void OnSelectionChanged()
    {
        if (disposed) return;
        minimap.InvalidateVisual();
    }

    private void SyncHeaderAndLease()
    {
        if (activeItemId is null)
        {
            titleItemId = null;
            overviewTitleLabel.Visibility = Visibility.Visible;
            cardTitleWrap.Visibility = Visibility.Collapsed;
            jumpToBoardButton.Visibility = Visibility.Collapsed;
            leaseChip.Visibility = Visibility.Collapsed;
            leaseWarning.Visibility = Visibility.Collapsed;
            return;
        }

        overviewTitleLabel.Visibility = Visibility.Collapsed;
        cardTitleWrap.Visibility = Visibility.Visible;
        jumpToBoardButton.Visibility = Visibility.Visible;

        BoardItem? item = state.FindLiveItem(activeItemId);
        // a box being typed in keeps its words, but only while it is still this card's
        if (titleItemId != activeItemId || !cardTitleBox.IsKeyboardFocusWithin)
        {
            titleItemId = activeItemId;
            titleShown = item?.Markdown?.Title ?? "";
            cardTitleBox.Text = titleShown;
        }

        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        EditingLease? lease = state.ActiveLeases.TryGetValue(activeItemId, out var liveLease) && liveLease.IsHeld(now)
            ? liveLease
            : item?.Markdown?.EditingBy is { } storedLease && storedLease.IsHeld(now) ? storedLease : null;

        if (lease is not null && !string.Equals(lease.ActorId, state.Manager.ActorId, StringComparison.Ordinal))
        {
            string nick = string.IsNullOrWhiteSpace(lease.Nickname) ? Tr("게스트", "Guest") : lease.Nickname;
            leaseChipText.Text = Tr($"{nick} 편집 중", $"Editing by {nick}");
            leaseChip.Visibility = Visibility.Visible;
            leaseWarningText.Text = Tr($"{nick} 편집 중입니다. 지금 수정하면 한쪽 내용이 덮어써질 수 있습니다.",
                $"{nick} is editing this card. Changes made now may overwrite each other.");
            leaseWarning.Visibility = Visibility.Visible;
        }
        else
        {
            leaseChip.Visibility = Visibility.Collapsed;
            leaseWarning.Visibility = Visibility.Collapsed;
        }
    }

    private void AttachLinkedFile(string? path)
    {
        linkedPath = path;
        if (string.IsNullOrWhiteSpace(path))
        {
            syncBar.Visibility = Visibility.Collapsed;
            return;
        }

        string fileName = Path.GetFileName(path);
        if (DocLink.IsNetwork(path))
        {
            syncStatusText.Text = Tr($"{fileName} · 네트워크 경로는 자동 동기화 제외", $"{fileName} · Network path excluded from auto-sync");
            syncReloadBtn.Visibility = Visibility.Collapsed;
            syncForceSaveBtn.Visibility = Visibility.Collapsed;
            syncBar.Visibility = Visibility.Visible;
            return;
        }

        if (!File.Exists(path))
        {
            syncStatusText.Text = Tr($"{fileName} · 연결된 파일 없음", $"{fileName} · Linked file not found");
            syncReloadBtn.Visibility = Visibility.Collapsed;
            syncForceSaveBtn.Visibility = Visibility.Visible;
            syncBar.Visibility = Visibility.Visible;
            return;
        }

        var file = new DocFile(path);
        DocText disk = file.Read();
        linkedFile = file;
        file.Touched += OnLinkedFileTouched;
        file.Watch();

        syncReloadBtn.Visibility = Visibility.Collapsed;
        syncForceSaveBtn.Visibility = Visibility.Collapsed;
        syncStatusText.Text = disk.ReadOnly is not null
            ? Tr($"{fileName} · 읽기 전용 ({disk.ReadOnly})", $"{fileName} · Read-only ({disk.ReadOnly})")
            : Tr($"{fileName} · 디스크 파일과 연결됨", $"{fileName} · Linked to disk file");
        syncBar.Visibility = Visibility.Visible;
    }

    private void DetachLinkedFile()
    {
        if (linkedFile is { } old)
        {
            old.Touched -= OnLinkedFileTouched;
            old.Dispose();
            linkedFile = null;
        }
        linkedPath = null;
        syncBar.Visibility = Visibility.Collapsed;
    }

    private void OnLinkedFileTouched()
    {
        DocFile? current = linkedFile;
        if (disposed || current is null) return;
        _ = Task.Run(() =>
        {
            var (diskState, now) = current.Peek();
            _ = Dispatcher.BeginInvoke(() =>
            {
                if (disposed || !ReferenceEquals(linkedFile, current)) return;
                if (diskState == DocState.Changed && now is not null)
                {
                    if (!dirty && !diskConflict)
                    {
                        current.Adopt(now);
                        ApplyExternalDiskText(now.Text);
                    }
                    else
                    {
                        diskConflict = true;
                        ShowDiskConflict(Tr("외부 프로그램이 연결된 .md 파일을 수정했습니다.", "External program modified the linked .md file."), canReload: true);
                    }
                }
                else if (diskState == DocState.Gone)
                {
                    diskConflict = true;
                    ShowDiskConflict(Tr("연결된 .md 파일이 이동되었거나 삭제되었습니다.", "Linked .md file was moved or deleted."), canReload: false);
                }
            });
        });
    }

    private void ApplyExternalDiskText(string text)
    {
        if (activeItemId is null) return;
        loading = true;
        try
        {
            pane.Text = text;
        }
        finally
        {
            loading = false;
        }
        state.ApplyOps([state.Session.Ops.SetField(activeItemId, "markdown.text", text)]);
    }

    private void ReloadFromLinkedFile()
    {
        if (linkedFile is null) return;
        DocText read = linkedFile.Read();
        if (read.Hash.Length == 0) return;
        diskConflict = false;
        dirty = false;
        ApplyExternalDiskText(read.Text);
        syncReloadBtn.Visibility = Visibility.Collapsed;
        syncForceSaveBtn.Visibility = Visibility.Collapsed;
        syncStatusText.Text = Tr($"{Path.GetFileName(linkedPath ?? "")} · 디스크에서 다시 읽음", $"{Path.GetFileName(linkedPath ?? "")} · Reloaded from disk");
    }

    private void SaveToLinkedFile(bool force)
    {
        if (string.IsNullOrWhiteSpace(linkedPath)) return;
        linkedFile ??= new DocFile(linkedPath);
        string text = pane.Text;
        DocFile file = linkedFile;
        _ = Task.Run(() =>
        {
            var (result, reason) = file.Save(text, force);
            _ = Dispatcher.BeginInvoke(() => HandleDiskSaveResult(result, reason));
        });
    }

    private void HandleDiskSaveResult(DocSaved result, string? reason)
    {
        if (disposed || linkedPath is null) return;
        string name = Path.GetFileName(linkedPath);
        switch (result)
        {
            case DocSaved.Saved:
                diskConflict = false;
                syncReloadBtn.Visibility = Visibility.Collapsed;
                syncForceSaveBtn.Visibility = Visibility.Collapsed;
                syncStatusText.Text = Tr($"{name} · 디스크 동기화됨", $"{name} · Synced to disk");
                break;
            case DocSaved.Conflict:
                diskConflict = true;
                ShowDiskConflict(Tr($"{name} · 외부 변경 충돌", $"{name} · External change conflict"), canReload: true);
                break;
            case DocSaved.Gone:
                diskConflict = true;
                ShowDiskConflict(Tr($"{name} · 파일 없음", $"{name} · File missing"), canReload: false);
                break;
            case DocSaved.Busy:
                syncStatusText.Text = Tr($"{name} · 다른 프로그램이 사용 중", $"{name} · In use by another program");
                break;
            default:
                syncStatusText.Text = Tr($"{name} · 동기화 실패", $"{name} · Sync failed") + (string.IsNullOrEmpty(reason) ? "" : " " + reason);
                break;
        }
    }

    private void ShowDiskConflict(string message, bool canReload)
    {
        syncStatusText.Text = message;
        syncReloadBtn.Visibility = canReload ? Visibility.Visible : Visibility.Collapsed;
        syncForceSaveBtn.Visibility = Visibility.Visible;
        syncBar.Visibility = Visibility.Visible;
    }

    private void RebuildTree()
    {
        treeList.Children.Clear();
        BoardDoc doc = state.Doc;

        // Overview entry
        treeList.Children.Add(MakeTreeRow(
            G.Document,
            Tr("개요 문서", "Overview document"),
            indent: 0,
            selected: activeItemId is null,
            () => FocusMarkdownItem("")));

        List<BoardItem> mdCards = doc.Items
            .Where(i => i.DeletedAt is null && i.Kind == BoardItemKind.Markdown)
            .ToList();

        var frameIds = new HashSet<string>(doc.Frames.Select(f => f.Id), StringComparer.Ordinal);
        foreach (var frame in doc.Frames)
        {
            List<BoardItem> inFrame = mdCards.Where(i => string.Equals(i.FrameId, frame.Id, StringComparison.Ordinal)).ToList();
            if (inFrame.Count == 0) continue;

            string frameName = string.IsNullOrWhiteSpace(frame.Title) ? Tr("이름 없는 프레임", "Untitled frame") : frame.Title;
            var groupLabel = Theme.T(frameName, 11, Theme.P.TextFaint, Theme.Semi);
            groupLabel.Margin = new Thickness(8, 10, 8, 3);
            treeList.Children.Add(groupLabel);

            foreach (var card in inFrame)
            {
                string id = card.Id;
                treeList.Children.Add(MakeTreeRow(
                    G.Page,
                    BoardOutlinePopover.CardLabel(card),
                    indent: 8,
                    selected: string.Equals(activeItemId, id, StringComparison.Ordinal),
                    () => FocusMarkdownItem(id)));
            }
        }

        List<BoardItem> unassigned = mdCards
            .Where(i => string.IsNullOrEmpty(i.FrameId) || !frameIds.Contains(i.FrameId))
            .ToList();
        if (unassigned.Count > 0)
        {
            var header = Theme.T(Tr("마크다운 카드", "Markdown cards"), 11, Theme.P.TextFaint, Theme.Semi);
            header.Margin = new Thickness(8, 10, 8, 3);
            treeList.Children.Add(header);
            foreach (var card in unassigned)
            {
                string id = card.Id;
                treeList.Children.Add(MakeTreeRow(
                    G.Page,
                    BoardOutlinePopover.CardLabel(card),
                    indent: 0,
                    selected: string.Equals(activeItemId, id, StringComparison.Ordinal),
                    () => FocusMarkdownItem(id)));
            }
        }
    }

    private static SmoothBorder MakeTreeRow(char glyph, string label, double indent, bool selected, Action click)
    {
        var rowGrid = new Grid();
        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        bool dewSelected = selected && UiStyle.Dew;
        Brush ink = dewSelected ? Palette.OffWhiteBrush : Theme.P.Text;
        Brush iconInk = dewSelected ? Palette.OffWhiteBrush : (selected ? Theme.P.Accent : Theme.P.TextFaint);

        var icon = Theme.Glyph(glyph, 11.5, iconInk);
        icon.Margin = new Thickness(0, 0, 7, 0);
        rowGrid.Children.Add(icon);

        var text = Theme.T(label, 12.5, ink, selected ? Theme.Semi : Theme.Medium);
        SetColumn(text, 1);
        rowGrid.Children.Add(text);

        var row = new SmoothBorder
        {
            Role = () => Radii.Row(7),
            Padding = new Thickness(8 + indent, 6, 8, 6),
            Margin = new Thickness(0, 1, 0, 1),
            Cursor = Cursors.Hand,
            Child = rowGrid,
        };
        if (dewSelected) DewTones.Select(row, true);
        else row.Background = selected ? Theme.P.Selected : Brushes.Transparent;

        row.MouseEnter += (_, _) =>
        {
            if (!selected) row.Background = Theme.P.Hover;
        };
        row.MouseLeave += (_, _) =>
        {
            if (!selected) row.Background = Brushes.Transparent;
        };
        row.MouseLeftButtonUp += (_, e) =>
        {
            click();
            e.Handled = true;
        };
        return row;
    }

    private void CreateNewMarkdownCard()
    {
        CommitCardTitle();
        FlushPending();
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var placement = new BoardPlacement(state.Doc);
        var (x, y) = placement.Next(340, 220, null);
        var item = BoardItem.Create(BoardItemKind.Markdown, now);
        item.X = x;
        item.Y = y;
        item.W = 340;
        item.H = 220;
        item.Z = placement.NextZ();
        item.Markdown!.Title = Tr("새 마크다운 카드", "New markdown card");
        item.Markdown.Text = "";

        state.ApplyOps([state.Session.Ops.UpsertItem(item, BoardOpFactory.NewBatchId())]);
        FocusMarkdownItem(item.Id);
        cardTitleBox.Focus();
        cardTitleBox.SelectAll();
    }

    private void JumpToBoard(string? targetId)
    {
        CommitCardTitle();
        FlushPending();
        state.SetViewMode(BoardViewMode.Board);
        if (!string.IsNullOrEmpty(targetId))
        {
            if (state.FindLiveItem(targetId) is not null) state.SetSelection([targetId], targetId, openWorkCardDock: false);
            state.RequestFocusItem(targetId);
        }
    }

    /// Compact minimap drawing frames and cards in simplified rectangles; clicking jumps back to Board view.
    private sealed class BoardMinimapCanvas : FrameworkElement
    {
        private readonly BoardUiState state;
        private readonly Action<string?> onJump;
        private readonly List<(string Id, Rect ScreenRect)> hitBoxes = [];
        private string? activeId;

        public BoardMinimapCanvas(BoardUiState state, Action<string?> onJump)
        {
            this.state = state;
            this.onJump = onJump;
            Cursor = Cursors.Hand;
            ToolTip = Tr("보드에서 해당 위치로 이동", "Jump to this position on the board");
        }

        public void SetActive(string? id)
        {
            activeId = id;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            hitBoxes.Clear();

            double w = ActualWidth;
            double h = ActualHeight;
            if (w <= 8 || h <= 8) return;

            BoardCanvasColors colors = BoardCanvasColors.FromTheme();
            var bgBrush = new SolidColorBrush(colors.Ground);
            bgBrush.Freeze();
            var borderPen = new Pen(new SolidColorBrush(colors.CardBorder), 1);
            borderPen.Freeze();
            dc.DrawRoundedRectangle(bgBrush, borderPen, new Rect(0.5, 0.5, w - 1, h - 1), 8, 8);

            BoardDoc doc = state.Doc;
            Rect bounds = BoardUiState.ComputeContentBounds(doc);
            if (bounds.IsEmpty) return;

            const double pad = 14;
            double availW = Math.Max(1, w - (pad * 2));
            double availH = Math.Max(1, h - (pad * 2));
            double scale = Math.Min(availW / Math.Max(1, bounds.Width), availH / Math.Max(1, bounds.Height));
            double offsetX = pad + ((availW - (bounds.Width * scale)) * 0.5) - (bounds.X * scale);
            double offsetY = pad + ((availH - (bounds.Height * scale)) * 0.5) - (bounds.Y * scale);

            Rect Map(double rx, double ry, double rw, double rh) => new(
                (rx * scale) + offsetX,
                (ry * scale) + offsetY,
                Math.Max(4, rw * scale),
                Math.Max(3, rh * scale));

            var frameFill = new SolidColorBrush(colors.FrameBg);
            frameFill.Freeze();
            var framePen = new Pen(new SolidColorBrush(colors.FrameBorder), 1);
            framePen.Freeze();
            foreach (var frame in doc.Frames)
            {
                Rect r = Map(frame.X, frame.Y, Math.Max(80, frame.W), Math.Max(80, frame.H));
                dc.DrawRoundedRectangle(frameFill, framePen, r, 3, 3);
                hitBoxes.Add((frame.Id, r));
            }

            var cardFill = new SolidColorBrush(colors.CardBg);
            cardFill.Freeze();
            var cardPen = new Pen(new SolidColorBrush(colors.CardBorder), 0.9);
            cardPen.Freeze();
            var activeFill = new SolidColorBrush(colors.AccentSoft);
            activeFill.Freeze();
            var activePen = new Pen(new SolidColorBrush(colors.Accent), 1.8);
            activePen.Freeze();

            foreach (var item in doc.Items.Where(i => i.DeletedAt is null).OrderBy(i => i.Z))
            {
                Rect r = Map(item.X, item.Y, Math.Max(40, item.W), Math.Max(40, item.H));
                bool isActive = string.Equals(item.Id, activeId, StringComparison.Ordinal);
                dc.DrawRoundedRectangle(isActive ? activeFill : cardFill, isActive ? activePen : cardPen, r, 2, 2);
                hitBoxes.Add((item.Id, r));
            }
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            Point pt = e.GetPosition(this);
            for (int i = hitBoxes.Count - 1; i >= 0; i--)
            {
                if (hitBoxes[i].ScreenRect.Contains(pt))
                {
                    onJump(hitBoxes[i].Id);
                    e.Handled = true;
                    return;
                }
            }

            onJump(activeId);
            e.Handled = true;
        }
    }
}
