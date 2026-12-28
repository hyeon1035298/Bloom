using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Board.App;
using Bloom.Board.Core;

namespace Bloom.Ui.Board;

internal enum BoardTool
{
    Select,
    Hand,
    Pen,
    Highlighter,
    Line,
    Arrow,
    Rect,
    Ellipse,
    Eraser,
    Laser,
    Sticky,
    Stamp,
    PinComment,
    Markdown,
    Typo,
    Frame,
}

internal enum BoardViewMode
{
    Board,
    Document,
}

internal enum BoardChatTab
{
    Ai,
    Team,
}

/// What the window's left side lists: every board, or what is on the open one.
internal enum BoardSideTab
{
    Boards,
    Outline,
}

/// A remote peer's live cursor in board world coordinates.
internal sealed record BoardRemoteCursor(string PeerId, string Nick, string ColorHex, double WorldX, double WorldY, long UpdatedMs);

/// Ephemeral laser pointer dot (world coordinates, fades out locally). `Stroke` numbers each press of its `Owner` (""
/// for this board's own pointer, else the guest's id): only dots of one owner's press are joined, so a new press while
/// the last trail still fades starts apart from it, and two people's trails never join.
internal sealed record BoardLaserDot(double WorldX, double WorldY, long CreatedMs, int Stroke, string Owner);

/// Drag-and-drop payload when dragging an AI or team chat bubble onto the board surface. `SurfaceId` names the live card
/// of the AI chat the bubble holds: that one moves to the board as a live card instead of becoming a note.
internal sealed record BoardChatDragPayload(
    string MessageId,
    string Author,
    string Text,
    bool FromAi,
    string? SourceUrl = null,
    string? MentionItemId = null,
    string? SurfaceId = null,
    string? SourceBoardId = null)
{
    public const string DragFormat = "Bloom.Board.ChatMessage";

    // A surface id is local to one chat. A text bubble carries its own contents.
    public bool CanDropOn(string boardId) => SurfaceId is null || SourceBoardId == boardId;
}

/// Pan/zoom math between screen (DIPs inside the surface) and board world coordinates.
internal sealed class BoardViewport
{
    public const double MinZoom = 0.1;
    public const double MaxZoom = 8.0;

    public double PanX { get; set; }

    public double PanY { get; set; }

    public double Zoom { get; private set; } = 1.0;

    /// How far this view zooms out and in: a board's limits unless what it shows needs others.
    public double Least { get; set; } = MinZoom;

    public double Most { get; set; } = MaxZoom;

    public void SetZoom(double zoom) => Zoom = Math.Clamp(zoom, Least, Most);

    public Point ScreenToWorld(Point screen) => new((screen.X - PanX) / Zoom, (screen.Y - PanY) / Zoom);

    public Point WorldToScreen(Point world) => new((world.X * Zoom) + PanX, (world.Y * Zoom) + PanY);

    public Rect WorldToScreen(Rect world) => new(
        (world.X * Zoom) + PanX,
        (world.Y * Zoom) + PanY,
        world.Width * Zoom,
        world.Height * Zoom);

    public Rect ScreenToWorld(Rect screen) => new(
        (screen.X - PanX) / Zoom,
        (screen.Y - PanY) / Zoom,
        screen.Width / Zoom,
        screen.Height / Zoom);

    public void ZoomAt(Point screenAnchor, double newZoom)
    {
        double clamped = Math.Clamp(newZoom, Least, Most);
        if (Math.Abs(clamped - Zoom) < 0.0001) return;
        Point worldBefore = ScreenToWorld(screenAnchor);
        Zoom = clamped;
        PanX = screenAnchor.X - (worldBefore.X * Zoom);
        PanY = screenAnchor.Y - (worldBefore.Y * Zoom);
    }

    /// `worldBounds` whole and in the middle of `area`, the part of the view (screen) that nothing floats over; an empty
    /// board's origin there at 100%.
    public void FitRect(Rect worldBounds, Rect area)
    {
        if (area.IsEmpty || area.Width < 1 || area.Height < 1) return;
        var middle = new Point(area.X + (area.Width * 0.5), area.Y + (area.Height * 0.5));
        if (worldBounds.IsEmpty || worldBounds.Width <= 1 || worldBounds.Height <= 1)
        {
            Zoom = 1.0;
            PanX = middle.X;
            PanY = middle.Y;
            return;
        }
        Zoom = Math.Clamp(Math.Min(area.Width / worldBounds.Width, area.Height / worldBounds.Height), MinZoom, 2.0);
        PanX = middle.X - ((worldBounds.X + (worldBounds.Width * 0.5)) * Zoom);
        PanY = middle.Y - ((worldBounds.Y + (worldBounds.Height * 0.5)) * Zoom);
    }
}

/// What the board is painted with. Its words, states and accent are the theme's; its ground, cards, dots, frames and links
/// are its own, the same in both styles, as the web viewer shows a guest the same board (Board/WebViewer/src/styles.css).
internal sealed record BoardCanvasColors(
    bool Dark,
    Color Ground,
    Color DotGrid,
    Color CardBg,
    Color CardBorder,
    Color Text,
    Color TextDim,
    Color TextFaint,
    Color Accent,
    Color AccentSoft,
    Color PeerBadgeBg,
    Color PeerBadgeText,
    Color SelectionFill,
    Color SelectionStroke,
    Color FrameBg,
    Color FrameBorder,
    Color LinkStroke,
    Color Ok,
    Color Warn,
    Color Danger)
{
    public static BoardCanvasColors FromTheme()
    {
        var ink = Theme.P;
        Color acc = ink.Accent.Color;
        if (ink.Dark)
        {
            return new BoardCanvasColors(
                Dark: true,
                Ground: Color.FromRgb(0x14, 0x14, 0x16),
                DotGrid: Color.FromArgb(0x2A, 0xA8, 0xA8, 0xB8),
                CardBg: Color.FromRgb(0x21, 0x21, 0x26),
                CardBorder: Color.FromArgb(0x1C, 0xEC, 0xED, 0xEE),
                Text: ink.Text.Color,
                TextDim: ink.TextDim.Color,
                TextFaint: ink.TextFaint.Color,
                Accent: acc,
                AccentSoft: Color.FromArgb(0x28, acc.R, acc.G, acc.B),
                PeerBadgeBg: Color.FromRgb(0x1F, 0x6F, 0xB0),
                PeerBadgeText: Color.FromRgb(0xFA, 0xFA, 0xFA),
                SelectionFill: Color.FromArgb(0x24, acc.R, acc.G, acc.B),
                SelectionStroke: acc,
                FrameBg: Color.FromArgb(0x09, 0xFA, 0xFA, 0xFB),
                FrameBorder: Color.FromArgb(0x1C, 0xFA, 0xFA, 0xFB),
                LinkStroke: Color.FromArgb(0x88, 0xB4, 0xB4, 0xC4),
                Ok: ink.Ok.Color,
                Warn: ink.Warn.Color,
                Danger: ink.Danger.Color);
        }

        return new BoardCanvasColors(
            Dark: false,
            Ground: Color.FromRgb(0xF3, 0xF3, 0xF6),
            DotGrid: Color.FromArgb(0x36, 0x68, 0x68, 0x78),
            CardBg: Color.FromRgb(0xFA, 0xFA, 0xFB),
            CardBorder: Color.FromArgb(0x26, 0x18, 0x18, 0x1B),
            Text: ink.Text.Color,
            TextDim: ink.TextDim.Color,
            TextFaint: ink.TextFaint.Color,
            Accent: acc,
            AccentSoft: Color.FromArgb(0x1F, acc.R, acc.G, acc.B),
            PeerBadgeBg: Color.FromRgb(0x1F, 0x6F, 0xB0),
            PeerBadgeText: Color.FromRgb(0xFA, 0xFA, 0xFA),
            SelectionFill: Color.FromArgb(0x1C, acc.R, acc.G, acc.B),
            SelectionStroke: acc,
            FrameBg: Color.FromArgb(0x0A, 0x18, 0x18, 0x1B),
            FrameBorder: Color.FromArgb(0x20, 0x18, 0x18, 0x1B),
            LinkStroke: Color.FromArgb(0x90, 0x58, 0x58, 0x68),
            Ok: ink.Ok.Color,
            Warn: ink.Warn.Color,
            Danger: ink.Danger.Color);
    }
}

/// Abstracts image bitmap retrieval for card/markup painters so BoardCardPainter stays decoupled from BoardLodCache.
internal interface IBoardImageProvider
{
    ImageSource? GetImage(string boardDir, string assetHash, string extension, int desiredPixelWidth, Action onDecoded);
}

/// Renders one BoardItem card onto a WPF DrawingContext (implemented by W2-B2).
internal interface IBoardCardPainter
{
    void DrawCard(
        DrawingContext dc,
        BoardItem item,
        BoardDoc doc,
        string boardDir,
        IBoardImageProvider images,
        double zoom,
        bool selected,
        bool hovered,
        bool dropHighlighted,
        BoardCanvasColors colors,
        Action requestRedraw);
}

/// Renders frames, links, strokes, stamps and pin comments onto a WPF DrawingContext (implemented by W2-B2).
internal interface IBoardMarkupPainter
{
    void DrawFrame(DrawingContext dc, BoardFrame frame, BoardDoc doc, bool selected, BoardCanvasColors colors);

    void DrawLink(DrawingContext dc, BoardLink link, BoardDoc doc, BoardCanvasColors colors);

    void DrawStroke(DrawingContext dc, BoardStroke stroke, BoardDoc doc, BoardCanvasColors colors);

    void DrawStamp(DrawingContext dc, BoardStamp stamp, BoardDoc doc, string boardDir, IBoardImageProvider images, BoardCanvasColors colors, Action requestRedraw);

    void DrawPinComment(DrawingContext dc, BoardPinComment comment, BoardDoc doc, bool selected, BoardCanvasColors colors);
}

/// The host's soft lock on a Markdown card it is writing while the board is shared: told to the guests at once,
/// renewed while the writing lasts, let go when it ends. UI thread only.
internal sealed class BoardHostLease
{
    private const long HoldMs = 30_000;
    private const long BeatMs = 10_000;

    private readonly BoardUiState state;
    private readonly DispatcherTimer beat = new() { Interval = TimeSpan.FromMilliseconds(BeatMs) };
    private Func<bool>? stillWriting;
    private string? itemId;
    private long saidAt;
    private bool said;

    public BoardHostLease(BoardUiState state)
    {
        this.state = state;
        beat.Tick += (_, _) =>
        {
            if (stillWriting?.Invoke() == true) Say(HoldMs);
            else Release();
        };
    }

    /// The card is being written: said now unless it was a moment ago, then renewed while `writing` answers true.
    public void Hold(string id, Func<bool> writing)
    {
        if (itemId != id) Release();
        itemId = id;
        stillWriting = writing;
        beat.Start();
        if (!said || Environment.TickCount64 - saidAt >= BeatMs) Say(HoldMs);
    }

    public void Release()
    {
        beat.Stop();
        if (said) Say(0); // a lease ending now is one let go
        said = false;
        itemId = null;
        stillWriting = null;
    }

    private void Say(long forMs)
    {
        if (itemId is null || state.Manager.GetShare(state.BoardId) is not { } share) return;
        share.PublishLease(itemId, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + forMs);
        saidAt = Environment.TickCount64;
        said = true;
    }
}

/// Shared UI state and coordinator for one open BoardWindow. Always mutated and read on the WPF UI thread.
internal sealed class BoardUiState
{
    private readonly HashSet<string> selectedItemIds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, BoardRemoteCursor> remoteCursors = new(StringComparer.Ordinal);
    private readonly Dictionary<string, EditingLease> activeLeases = new(StringComparer.Ordinal);
    private readonly List<string> aiContextIds = [];

    public BoardUiState(BoardManager manager, string boardId, string localNick = "나")
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentException.ThrowIfNullOrEmpty(boardId);
        Manager = manager;
        BoardId = boardId;
        LocalNick = string.IsNullOrWhiteSpace(localNick) ? "나" : localNick.Trim();
        Session = manager.Open(boardId);
        BoardDir = manager.BoardDir(boardId);
        Doc = manager.Snapshot(boardId);
    }

    public BoardManager Manager { get; }

    public string BoardId { get; }

    public string BoardDir { get; }

    public string LocalNick { get; set; }

    public BoardSession Session { get; }

    /// The manager closed the board or is closing it (the board deleted): it takes no more edits and shows as it last
    /// stood. Asking the manager for it would throw, or open the board again.
    private bool Gone => Session.IsClosed || Manager.IsClosing(BoardId);

    public BoardDoc Doc { get; private set; }

    public BoardViewport Viewport { get; } = new();

    public IReadOnlySet<string> SelectedItemIds => selectedItemIds;

    public string? PrimarySelectedId { get; private set; }

    public string? SelectedFrameId { get; private set; }

    public string? SelectedCommentId { get; private set; }

    public BoardTool Tool { get; private set; } = BoardTool.Select;

    private string penHex = BoardInks.Pen, highlighterHex = BoardInks.Highlighter, shapeHex = BoardInks.Shape;
    private double strokeWidth = BoardInks.Widths[1];
    private string stampKind = "approve";
    private StickyColor stickyColor = StickyColor.Amber;

    /// The colour the tool in hand draws in.
    public string ActiveStrokeColorHex
    {
        get => StrokeHexOf(Tool);
        set
        {
            if (Tool == BoardTool.Pen) SetInk(ref penHex, value);
            else if (Tool == BoardTool.Highlighter) SetInk(ref highlighterHex, value);
            else SetInk(ref shapeHex, value);
        }
    }

    /// The pen, the highlighter and the shapes each keep a colour of their own.
    public string StrokeHexOf(BoardTool tool) => tool switch
    {
        BoardTool.Pen => penHex,
        BoardTool.Highlighter => highlighterHex,
        _ => shapeHex,
    };

    public double ActiveStrokeWidth
    {
        get => strokeWidth;
        set => SetInk(ref strokeWidth, value);
    }

    public string ActiveStampKind
    {
        get => stampKind;
        set => SetInk(ref stampKind, value);
    }

    public StickyColor ActiveStickyColor
    {
        get => stickyColor;
        set => SetInk(ref stickyColor, value);
    }

    /// What a tool draws with changed: its colour, its width, the stamp.
    public event Action? InkChanged;

    private void SetInk<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        InkChanged?.Invoke();
    }

    public bool ShowMarkup { get; private set; } = true;

    public BoardViewMode ViewMode { get; private set; } = BoardViewMode.Board;

    /// The chat column at the window's right is open (AI and 팀원 in the bottom row).
    public bool ChatOpen { get; private set; }

    public BoardChatTab ChatTab { get; private set; } = BoardChatTab.Ai;

    private int aiUnread, teamUnread;

    /// The board's view as it is laid out now (DIPs); empty until then. The surface keeps it.
    public Size ViewSize { get; set; }

    public bool SharePopoverOpen { get; private set; }

    public IReadOnlyDictionary<string, BoardRemoteCursor> RemoteCursors => remoteCursors;

    public IReadOnlyDictionary<string, EditingLease> ActiveLeases => activeLeases;

    public event Action? SnapshotChanged;

    public event Action? SelectionChanged;

    public event Action? ViewportChanged;

    public event Action? ToolChanged;

    public event Action? UiModeChanged;

    public event Action<string>? FocusItemRequested;

    public event Action<string>? EditItemRequested;

    /// A frame's name is to be typed.
    public event Action<string>? EditFrameRequested;

    public event Action<string>? EditCommentRequested;

    public event Action<string>? OpenInDocViewRequested;

    /// A notice for the board window's notice stack (a saved file, a save that failed).
    public event Action<BoardNotice>? NoticePosted;

    public void PostNotice(BoardNotice notice) => NoticePosted?.Invoke(notice);

    /// A few words on what was just done, for the line over the board's foot (BoardToast).
    public event Action<string>? Told;

    public void Tell(string words) => Told?.Invoke(words);

    /// The cards sent with AI에게 보내기: the AI chat's context until its next turn is sent or the user clears it,
    /// whatever is selected meanwhile. Empty: the selection goes along instead.
    public IReadOnlyList<string> AiContextIds => aiContextIds;

    public event Action? AiContextChanged;

    /// The AI chat's prompt box should take the caret (after AI에게 보내기 opened it).
    public event Action? AiBoxFocusRequested;

    public void RefreshSnapshot()
    {
        if (Gone) return;
        Doc = Manager.Snapshot(BoardId);
        if (PrimarySelectedId is not null && !Doc.Items.Any(i => i.Id == PrimarySelectedId && i.DeletedAt is null))
        {
            selectedItemIds.RemoveWhere(id => !Doc.Items.Any(i => i.Id == id && i.DeletedAt is null));
            PrimarySelectedId = selectedItemIds.FirstOrDefault();
            SelectionChanged?.Invoke();
        }
        if (aiContextIds.RemoveAll(id => FindLiveItem(id) is null) > 0) AiContextChanged?.Invoke();
        SnapshotChanged?.Invoke();
    }

    /// AI에게 보내기: the cards pinned as the AI chat's context, the chat opened on its AI tab and its prompt box focused.
    public void SendToAi(IEnumerable<string> itemIds)
    {
        SetAiContext(itemIds);
        SetChatOpen(true, BoardChatTab.Ai);
        AiBoxFocusRequested?.Invoke();
    }

    /// The live cards among `itemIds` pinned as the AI chat's context (none: the pin cleared).
    public void SetAiContext(IEnumerable<string> itemIds)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        var next = itemIds.Distinct(StringComparer.Ordinal).Where(id => FindLiveItem(id) is not null).ToList();
        if (next.SequenceEqual(aiContextIds, StringComparer.Ordinal)) return;
        aiContextIds.Clear();
        aiContextIds.AddRange(next);
        AiContextChanged?.Invoke();
    }

    public void ClearAiContext() => SetAiContext([]);

    public BoardItem? FindLiveItem(string? id) =>
        string.IsNullOrEmpty(id) ? null : Doc.Items.FirstOrDefault(i => i.Id == id && i.DeletedAt is null);

    /// The selected card when it is one picture alone: a line over it stands in for its work card (BoardImageLine). A
    /// picture card without a picture, as a file from elsewhere may hold, has nothing for that line.
    public BoardItem? LonePicture =>
        selectedItemIds.Count == 1 && FindLiveItem(PrimarySelectedId) is { Kind: BoardItemKind.Image, Image: not null } picture ? picture : null;

    /// The line over a picture was asked for the rest, its work card. Until another card is selected.
    public bool WorkCardAsked { get; private set; }

    public event Action? WorkCardAskedChanged;

    public void SetWorkCardAsked(bool asked)
    {
        if (WorkCardAsked == asked) return;
        WorkCardAsked = asked;
        WorkCardAskedChanged?.Invoke();
    }

    /// The cards selected; their work card shows beside them (BoardWorkCardFloat).
    public void SetSelection(IEnumerable<string> itemIds, string? primaryId = null)
    {
        string? before = PrimarySelectedId;
        SelectCards(itemIds, primaryId);
        if (before != PrimarySelectedId) WorkCardAsked = false; // before anyone is told of the new selection
        SelectionChanged?.Invoke();
    }

    private void SelectCards(IEnumerable<string> itemIds, string? primaryId)
    {
        selectedItemIds.Clear();
        foreach (string id in itemIds)
            if (FindLiveItem(id) is not null) selectedItemIds.Add(id);
        PrimarySelectedId = primaryId is not null && selectedItemIds.Contains(primaryId)
            ? primaryId
            : selectedItemIds.FirstOrDefault();
        SelectedFrameId = null;
        SelectedCommentId = null;
    }

    public void ClearSelection()
    {
        if (selectedItemIds.Count == 0 && SelectedFrameId is null && SelectedCommentId is null) return;
        selectedItemIds.Clear();
        PrimarySelectedId = null;
        WorkCardAsked = false;
        SelectedFrameId = null;
        SelectedCommentId = null;
        SelectionChanged?.Invoke();
    }

    public void SelectFrame(string? frameId)
    {
        selectedItemIds.Clear();
        PrimarySelectedId = null;
        SelectedCommentId = null;
        SelectedFrameId = frameId;
        SelectionChanged?.Invoke();
    }

    public void SelectComment(string? commentId)
    {
        selectedItemIds.Clear();
        PrimarySelectedId = null;
        SelectedFrameId = null;
        SelectedCommentId = commentId;
        SelectionChanged?.Invoke();
    }

    public void SetTool(BoardTool tool)
    {
        if (Tool == tool) return;
        Tool = tool;
        ToolChanged?.Invoke();
    }

    public void SetShowMarkup(bool show)
    {
        if (ShowMarkup == show) return;
        ShowMarkup = show;
        UiModeChanged?.Invoke();
    }

    public void SetViewMode(BoardViewMode mode)
    {
        if (ViewMode == mode) return;
        ViewMode = mode;
        UiModeChanged?.Invoke();
    }

    /// The chat column opened or closed, on `tab` when one is given.
    public void SetChatOpen(bool open, BoardChatTab? tab = null)
    {
        bool changed = ChatOpen != open;
        ChatOpen = open;
        if (tab is { } t && ChatTab != t)
        {
            ChatTab = t;
            changed = true;
        }
        if (changed) UiModeChanged?.Invoke();
    }

    /// AI or 팀원 in the bottom row: its conversation opened, the open one's button closes the column.
    public void ToggleChat(BoardChatTab tab) => SetChatOpen(!ChatOpen || ChatTab != tab, tab);

    /// Messages that came in on a conversation while it was not looked at.
    public int UnreadOf(BoardChatTab tab) => tab == BoardChatTab.Ai ? aiUnread : teamUnread;

    public event Action? UnreadChanged;

    public void SetUnread(BoardChatTab tab, int count)
    {
        ref int kept = ref (tab == BoardChatTab.Ai ? ref aiUnread : ref teamUnread);
        if (kept == count) return;
        kept = count;
        UnreadChanged?.Invoke();
    }

    /// The Markdown card the document view shows; null: the overview document.
    public string? DocItemId { get; private set; }

    public event Action? DocItemChanged;

    public void SetDocItem(string? itemId)
    {
        if (DocItemId == itemId) return;
        DocItemId = itemId;
        DocItemChanged?.Invoke();
    }

    public void SetSharePopoverOpen(bool open)
    {
        if (SharePopoverOpen == open) return;
        SharePopoverOpen = open;
        UiModeChanged?.Invoke();
    }

    public void NotifyViewportChanged() => ViewportChanged?.Invoke();

    public void RequestFocusItem(string itemId) => FocusItemRequested?.Invoke(itemId);

    public void RequestEditItem(string itemId) => EditItemRequested?.Invoke(itemId);

    public void RequestEditFrame(string frameId) => EditFrameRequested?.Invoke(frameId);

    public void RequestEditComment(string commentId) => EditCommentRequested?.Invoke(commentId);

    public void RequestOpenInDocView(string itemId)
    {
        SetViewMode(BoardViewMode.Document);
        OpenInDocViewRequested?.Invoke(itemId);
    }

    public void UpdateRemoteCursor(BoardRemoteCursor cursor)
    {
        remoteCursors[cursor.PeerId] = cursor;
        ViewportChanged?.Invoke();
    }

    /// A guest's laser dot while its laser is down: drawn in the same fading trail as the board's own.
    public event Action<BoardLaserDot>? RemoteLaserDot;

    public void AddRemoteLaserDot(BoardLaserDot dot) => RemoteLaserDot?.Invoke(dot);

    public void UpdateLease(string itemId, EditingLease lease)
    {
        activeLeases[itemId] = lease;
        SnapshotChanged?.Invoke();
    }

    /// True while ApplyOps hands this window's edit to the manager (its change event comes back meanwhile, on this
    /// thread): the window refreshes for it here, not again.
    public bool ApplyingOwnOps { get; private set; }

    public void ApplyOps(IReadOnlyList<BoardOp> ops)
    {
        if (ops.Count == 0 || Gone) return;
        ApplyingOwnOps = true;
        try
        {
            Manager.ApplyLocal(BoardId, ops);
        }
        finally
        {
            ApplyingOwnOps = false;
        }
        RefreshSnapshot();
    }

    public void Undo()
    {
        if (Gone) return;
        Manager.Undo(BoardId);
        RefreshSnapshot();
    }

    public void Redo()
    {
        if (Gone) return;
        Manager.Redo(BoardId);
        RefreshSnapshot();
    }

    public double NextZ() => Doc.Items.Where(i => i.DeletedAt is null).Select(i => i.Z).DefaultIfEmpty(0).Max() + 1;

    /// Single source of truth for dropping a chat bubble (AI or Team) or clicking [보드로 보내기].
    /// Dropped onto a card -> attaches a BoardPinComment to that card; dropped on empty board -> Sticky or Markdown card.
    /// A live card of the AI chat moves to the board at the point wherever it is dropped (MoveChatSurfaceAt).
    public string DropChatMessageAt(BoardChatDragPayload payload, double worldX, double worldY, string? targetItemId = null)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (!payload.CanDropOn(BoardId)) return "";
        if (payload.SurfaceId is { } surfaceId) return MoveChatSurfaceAt(surfaceId, worldX, worldY) ?? "";
        string text = (payload.Text ?? "").Trim();
        if (text.Length == 0) return "";
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        string batch = BoardOpFactory.NewBatchId();

        if (!string.IsNullOrEmpty(targetItemId) && FindLiveItem(targetItemId) is { } card)
        {
            var pin = new BoardPinComment
            {
                Id = BoardOpFactory.NewId(),
                TargetItemId = card.Id,
                X = worldX,
                Y = worldY,
                Author = string.IsNullOrWhiteSpace(payload.Author) ? LocalNick : payload.Author,
                Text = text,
                CreatedAt = now,
                Resolved = false,
            };
            ApplyOps([Session.Ops.UpsertComment(pin, batch)]);
            SelectComment(pin.Id);
            return pin.Id;
        }

        bool asMarkdown = (payload.FromAi && (text.Length > 180 || text.Contains('\n'))) || text.Length > 260;
        if (asMarkdown)
        {
            var item = BoardItem.Create(BoardItemKind.Markdown, now);
            item.X = worldX;
            item.Y = worldY;
            item.W = 320;
            item.H = Math.Clamp(160 + (text.Length / 3), 180, 420);
            item.Z = NextZ();
            item.Markdown!.Title = payload.FromAi ? Tr("AI 노트", "AI note") : Tr($"{payload.Author} 메모", $"Note from {payload.Author}");
            item.Markdown.Text = string.IsNullOrWhiteSpace(payload.SourceUrl)
                ? text
                : text + "\n\n" + Tr("출처", "Source:") + " " + payload.SourceUrl;
            ApplyOps([Session.Ops.UpsertItem(item, batch)]);
            SetSelection([item.Id], item.Id);
            return item.Id;
        }

        var sticky = BoardItem.Create(BoardItemKind.Sticky, now);
        sticky.X = worldX;
        sticky.Y = worldY;
        sticky.W = 220;
        sticky.H = Math.Clamp(120 + (text.Length / 2), 130, 260);
        sticky.Z = NextZ();
        sticky.Sticky!.Text = string.IsNullOrWhiteSpace(payload.Author) || payload.FromAi
            ? text
            : $"{text}\n{payload.Author}";
        sticky.Sticky.ColorSlot = payload.FromAi ? StickyColor.Sky : ActiveStickyColor;
        ApplyOps([Session.Ops.UpsertItem(sticky, batch)]);
        SetSelection([sticky.Id], sticky.Id);
        return sticky.Id;
    }

    /// A live card of the AI chat sent to the board: it becomes a live card at (worldX, worldY) as the user's own step
    /// (one Ctrl+Z), its chat file keeps only the card's id (BoardUiChatStore.MoveToBoard), and the card is selected.
    /// The card's id; null when the surface is gone or was moved already.
    public string? MoveChatSurfaceAt(string surfaceId, double worldX, double worldY)
    {
        if (Gone) return null;
        string? id;
        ApplyingOwnOps = true;
        try
        {
            id = Manager.UiChat.MoveToBoard(BoardId, surfaceId, worldX, worldY);
        }
        finally
        {
            ApplyingOwnOps = false;
        }
        RefreshSnapshot();
        if (id is not null) SetSelection([id], id);
        return id;
    }

    /// The upright box round the board's cards, turned ones as they lie, and its frames; empty for a board with neither.
    public static Rect ComputeContentBounds(BoardDoc doc)
    {
        Rect bounds = Rect.Empty;
        foreach (var item in doc.Items)
        {
            if (item.DeletedAt is not null) continue;
            var card = new Rect(item.X, item.Y, Math.Max(40, item.W), Math.Max(40, item.H));
            if (item.Rotation % 360 != 0)
            {
                Rect drawn = WpfBoardSurface.ItemBounds(item); // it turns about this one's middle
                var turn = Matrix.Identity;
                turn.RotateAt(item.Rotation, drawn.X + (drawn.Width / 2), drawn.Y + (drawn.Height / 2));
                card.Transform(turn);
            }
            bounds.Union(card);
        }
        foreach (var frame in doc.Frames)
            bounds.Union(new Rect(frame.X, frame.Y, Math.Max(80, frame.W), Math.Max(80, frame.H)));
        return bounds;
    }
}
