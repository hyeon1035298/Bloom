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
using Ellipse = System.Windows.Shapes.Ellipse;

namespace Bloom.Ui.Board;

/// The document view beside the window's outline: Bloom's MdPane on the overview document or a Markdown card, kept in
/// step with a linked .md file (DocFile), and at the right a small map of the board that marks the open card and leads
/// back to it. In a narrow view the map goes.
internal sealed class BoardDocumentView : Grid, IStyled, IDisposable
{
    private const double MapWidth = 214, MapNeeds = 680;
    private const double TextWidth = 680, TextLead = 26, HeadHeight = BoardHeaderBar.BarHeight, NoteSize = TextSize.Aside;
    private const string ViewKey = "view", EditKey = "edit";

    private static readonly Thickness MapRoom = new(8, 0, 16, 0);

    private readonly BoardUiState state;

    private readonly Grid editorColumn = new() { Margin = new Thickness(TextLead, 0, 0, 0) };
    private readonly StackPanel map = new() { Margin = MapRoom };
    private readonly Segmented modeSwitch;
    private readonly ColumnDefinition mapColumn = new();

    // 편집 or 보기 as last chosen: a text is drawn first, an empty one is there to be written
    private bool reading = true;
    private readonly TextBlock overviewTitleLabel;
    private readonly SmoothBorder cardTitleWrap;
    private readonly TextBox cardTitleBox;
    private readonly StackPanel leaseChip;
    private readonly TextBlock leaseChipText;
    private readonly SmoothBorder jumpToBoardButton;

    private readonly SmoothBorder syncBar;
    private readonly TextBlock syncStatusText;
    private readonly SmoothBorder syncReloadBtn;
    private readonly SmoothBorder syncForceSaveBtn;

    private readonly SmoothBorder leaseWarning;
    private readonly TextBlock leaseWarningText;

    private readonly Border paneHost = new();
    private readonly BoardMinimap minimap;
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

    public BoardDocumentView(BoardUiState state, IBoardImageProvider pictures)
    {
        ArgumentNullException.ThrowIfNull(state);
        this.state = state;
        hostLease = new BoardHostLease(state);

        // the text takes the room up to a comfortable line, what is left beside it stays free
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = TextWidth });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.001, GridUnitType.Star) });
        ColumnDefinitions.Add(mapColumn);
        SizeChanged += (_, e) => ShareRoom(e.NewSize.Width);
        ShareRoom(MapNeeds);

        // The head, a warning while a guest edits, the state of a linked .md file, the text
        editorColumn.RowDefinitions.Add(new RowDefinition { Height = new GridLength(HeadHeight) });
        editorColumn.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        editorColumn.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var topBar = new DockPanel { Margin = new Thickness(14, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };

        var rightTools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        leaseChipText = Theme.T("", TextSize.Aside, Theme.P.TextDim);
        leaseChip = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 12, 0), Visibility = Visibility.Collapsed };
        leaseChip.Children.Add(WarnDot());
        leaseChip.Children.Add(leaseChipText);
        rightTools.Children.Add(leaseChip);

        jumpToBoardButton = BoardPanelKit.TextButton(Tr("보드에서 보기", "Show on board"), () => JumpToBoard(activeItemId));
        jumpToBoardButton.Margin = new Thickness(0, 0, 8, 0);
        jumpToBoardButton.Visibility = Visibility.Collapsed;
        rightTools.Children.Add(jumpToBoardButton);

        modeSwitch = new Segmented([(ViewKey, Tr("보기", "View")), (EditKey, Tr("편집", "Edit"))], ViewKey);
        modeSwitch.TakeKeyboard(arrows: true);
        modeSwitch.Picked += mode => SwitchMode(mode == ViewKey);
        rightTools.Children.Add(modeSwitch);

        DockPanel.SetDock(rightTools, Dock.Right);
        topBar.Children.Add(rightTools);

        var headGlyph = Theme.Glyph(G.Document, 14, Theme.P.TextDim);
        headGlyph.Margin = new Thickness(0, 0, 9, 0);
        DockPanel.SetDock(headGlyph, Dock.Left);
        topBar.Children.Add(headGlyph);

        overviewTitleLabel = Theme.T(Tr("개요 문서", "Overview document"), 14, Theme.P.Text, Theme.Semi);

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
            Role = () => Radii.Control(28),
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

        // External .md disk sync bar
        syncStatusText = Theme.T("", NoteSize, Theme.P.TextDim);
        syncReloadBtn = BoardPanelKit.TextButton(Tr("다시 읽기", "Reload"), ReloadFromLinkedFile);
        syncReloadBtn.Margin = new Thickness(ActionButton.Gap, 0, 0, 0);
        syncReloadBtn.Visibility = Visibility.Collapsed;
        syncForceSaveBtn = BoardPanelKit.TextButton(Tr("고친 내용 저장", "Save my edits"), () => SaveToLinkedFile(force: true));
        syncForceSaveBtn.Margin = new Thickness(ActionButton.Gap, 0, 0, 0);
        syncForceSaveBtn.Visibility = Visibility.Collapsed;

        var syncRow = new DockPanel();
        var syncIcon = Theme.Glyph(G.Link, 13, Theme.P.TextDim);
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
            Role = () => Radii.Raised,
            Background = Theme.P.Card,
            BorderBrush = Theme.P.CardLine,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 6, 8, 6),
            Margin = new Thickness(12, 8, 12, 2),
            Visibility = Visibility.Collapsed,
            Child = syncRow,
        };

        // a guest holds this card: said above the editor, which stays usable
        leaseWarningText = Theme.T("", NoteSize, Theme.P.Text, ellipsis: false);
        leaseWarningText.TextWrapping = TextWrapping.Wrap;
        var warnDot = WarnDot();
        var warnRow = new DockPanel();
        DockPanel.SetDock(warnDot, Dock.Left);
        warnRow.Children.Add(warnDot);
        warnRow.Children.Add(leaseWarningText);
        leaseWarning = new SmoothBorder
        {
            Role = () => Radii.Raised,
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
        SetRow(notices, 1);
        editorColumn.Children.Add(notices);

        SetRow(paneHost, 2);
        editorColumn.Children.Add(paneHost);
        Children.Add(editorColumn);

        var mapHead = Theme.T(Tr("보드에서의 위치", "Position on board"), 14, Theme.P.Text, Theme.Semi);
        map.Children.Add(new Border { Height = HeadHeight, Child = mapHead });
        minimap = new BoardMinimap(state, pictures, JumpToBoard);
        map.Children.Add(minimap);
        map.Children.Add(minimap.Caption);
        SetColumn(map, 2);
        Children.Add(map);

        saver = Saver.ForUi(CaptureCommit, 350);
        pane = BuildPane(state.Doc.Meta.OverviewMarkdown ?? "", state.BoardDir);
        MountPane(pane);

        state.SnapshotChanged += OnSnapshotChanged;
        SyncHeaderAndLease();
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

    /// The text and the map in a view `width` wide.
    private void ShareRoom(double width)
    {
        map.Visibility = width < MapNeeds ? Visibility.Collapsed : Visibility.Visible;
        mapColumn.Width = new GridLength(width < MapNeeds ? 0 : MapWidth);
    }

    public void Restyle()
    {
        if (ActualWidth > 0) ShareRoom(ActualWidth);
        minimap.InvalidateVisual();
    }

    private static Ellipse WarnDot() => new() { Width = 7, Height = 7, Fill = Theme.P.Warn, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };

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
    }

    private MdPane BuildPane(string text, string? baseDir)
    {
        var p = new MdPane(text, startInView: reading && !string.IsNullOrWhiteSpace(text), baseDir, readOnly: false, document: true)
        {
            OpenLink = url => FollowDocumentLink(url, baseDir),
        };
        p.Edited += OnPaneEdited;
        p.ModeChanged += SyncMode;
        return p;
    }

    /// 보기 or 편집.
    private void SwitchMode(bool view)
    {
        if (view == pane.InView) return;
        reading = view;
        pane.InView = view;
        if (!view) pane.KeyTarget.Focus();
    }

    private void SyncMode()
    {
        if (!disposed) modeSwitch.Set(pane.InView ? ViewKey : EditKey);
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
        if (pane is not null && !ReferenceEquals(pane, next))
        {
            pane.Edited -= OnPaneEdited;
            pane.ModeChanged -= SyncMode;
        }
        pane = next;
        paneHost.Child = next;
        SyncMode();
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

            MountPane(BuildPane(text, baseDir));

            AttachLinkedFile(diskPath);
            SyncHeaderAndLease();
            minimap.SetActive(activeItemId);
            state.SetDocItem(activeItemId);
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
            _ = Dispatcher.BeginInvoke(() => HandleDiskSaveResult(fileToWrite, result, reason));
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
    }

    private void OnSnapshotChanged()
    {
        if (disposed) return;

        if (activeItemId is not null && state.FindLiveItem(activeItemId) is null)
        {
            LoadTarget(null);
            minimap.Refresh();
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
        minimap.Refresh();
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
            syncStatusText.Text = Tr($"{fileName}, 네트워크 폴더의 파일이라 자동으로 맞추지 않습니다", $"{fileName}, in a network folder, not synced automatically");
            syncReloadBtn.Visibility = Visibility.Collapsed;
            syncForceSaveBtn.Visibility = Visibility.Collapsed;
            syncBar.Visibility = Visibility.Visible;
            return;
        }

        if (!File.Exists(path))
        {
            syncStatusText.Text = Tr($"{fileName}, 연결된 파일 없음", $"{fileName}, linked file not found");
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
            ? Tr($"{fileName}, 읽기 전용 ({disk.ReadOnly})", $"{fileName}, read-only ({disk.ReadOnly})")
            : Tr($"{fileName}, 파일과 연결됨", $"{fileName}, linked to the file");
        syncBar.Visibility = Visibility.Visible;
        // Reading the file establishes its hash, not that the card was based on these bytes.
        diskConflict = disk.ReadOnly is not null || disk.Text != DocFile.Lf(pane.Text);
        if (diskConflict && disk.ReadOnly is null) ShowDiskConflict(ChangedOutside, canReload: true);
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
                    if (now.ReadOnly is not null)
                    {
                        diskConflict = true;
                        syncStatusText.Text = Tr($"{Path.GetFileName(current.Path)}, 읽기 전용 ({now.ReadOnly})", $"{Path.GetFileName(current.Path)}, read-only ({now.ReadOnly})");
                        syncReloadBtn.Visibility = syncForceSaveBtn.Visibility = Visibility.Collapsed;
                    }
                    else if (!dirty && !diskConflict)
                    {
                        current.Adopt(now);
                        ApplyExternalDiskText(now.Text);
                    }
                    else
                    {
                        diskConflict = true;
                        ShowDiskConflict(ChangedOutside, canReload: true);
                    }
                }
                else if (diskState == DocState.Gone)
                {
                    diskConflict = true;
                    ShowDiskConflict(GoneOutside, canReload: false);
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
        if (read.Hash.Length == 0 || read.ReadOnly is not null) return;
        diskConflict = false;
        dirty = false;
        ApplyExternalDiskText(read.Text);
        syncReloadBtn.Visibility = Visibility.Collapsed;
        syncForceSaveBtn.Visibility = Visibility.Collapsed;
        syncStatusText.Text = Tr($"{Path.GetFileName(linkedPath ?? "")}, 파일에서 다시 읽음", $"{Path.GetFileName(linkedPath ?? "")}, reloaded from the file");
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
            _ = Dispatcher.BeginInvoke(() => HandleDiskSaveResult(file, result, reason));
        });
    }

    private void HandleDiskSaveResult(DocFile file, DocSaved result, string? reason)
    {
        if (disposed || linkedPath is null || linkedFile != file) return;
        string name = Path.GetFileName(linkedPath);
        switch (result)
        {
            case DocSaved.Saved:
                diskConflict = false;
                syncReloadBtn.Visibility = Visibility.Collapsed;
                syncForceSaveBtn.Visibility = Visibility.Collapsed;
                syncStatusText.Text = Tr($"{name}, 파일에 저장됨", $"{name}, saved to the file");
                break;
            case DocSaved.Conflict:
                diskConflict = true;
                ShowDiskConflict(ChangedOutside, canReload: true);
                break;
            case DocSaved.Gone:
                diskConflict = true;
                ShowDiskConflict(GoneOutside, canReload: false);
                break;
            case DocSaved.Busy:
                syncStatusText.Text = Tr($"{name}, 다른 프로그램이 사용 중", $"{name}, in use by another program");
                break;
            default:
                syncStatusText.Text = Tr($"{name}, 동기화 실패", $"{name}, sync failed") + (string.IsNullOrEmpty(reason) ? "" : " " + reason);
                break;
        }
    }

    /// The document window's words for the same (DocWindow).
    private static string ChangedOutside => Tr("다른 앱이 이 파일을 바꿨습니다", "Another app changed this file");

    private static string GoneOutside => Tr("파일이 삭제되었거나 이동되었습니다. 글은 여기에 그대로 있습니다", "File was deleted or moved. Your text is still here");

    private void ShowDiskConflict(string message, bool canReload)
    {
        syncStatusText.Text = message;
        syncReloadBtn.Visibility = canReload ? Visibility.Visible : Visibility.Collapsed;
        syncForceSaveBtn.Visibility = Visibility.Visible;
        syncBar.Visibility = Visibility.Visible;
    }

    /// A new empty Markdown card, opened here with its title ready to be typed over.
    public void CreateNewMarkdownCard()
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
            if (state.FindLiveItem(targetId) is not null) state.SetSelection([targetId], targetId);
            state.RequestFocusItem(targetId);
        }
    }
}
