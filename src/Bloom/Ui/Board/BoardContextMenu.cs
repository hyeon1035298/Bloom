using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// The board's right-click menu, at the mouse: built from what was right-clicked and the selection (the surface has
/// already selected it), with the steps that follow (the lab kinds, the finished lab sessions). Actions that are
/// plain board ops run here; deleting and pasting are the surface's and come in as delegates. UI thread.
internal sealed class BoardContextMenu
{
    private readonly BoardUiState state;
    private readonly PopupMenu menu = new();
    private readonly PickerMenu labResults = new(BoardLabResults.ListWidth);

    public BoardContextMenu(BoardUiState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        this.state = state;
    }

    public bool IsOpen => menu.IsOpen || labResults.IsOpen;

    /// ↑↓ Enter Esc while one of its lists is open (the window passes its keys here first).
    public bool HandleKey(Key key) => (menu.IsOpen && menu.HandleKey(key)) || (labResults.IsOpen && labResults.HandleKey(key));

    public void Close()
    {
        menu.Close();
        labResults.Close();
    }

    /// The selected cards: 연결 (one card: the next card pressed is connected to it) or, for two, 연결 or 연결 끊기 and for
    /// two pictures 비교 카드로 합치기, 이미지로 저장, 고정 or 고정 해제, AI에게 보내기, 실험실로 보내기 (when a lab kind takes
    /// one of them), 삭제 (when one is not pinned). The surface does connecting from one card, saving and deleting.
    public void OpenForCards(CardActions actions)
    {
        if (CardItems(actions) is { Count: > 0 } items) menu.Open(items);
    }

    /// OpenForCards' rows (empty: no live card selected); QA draws them without opening the menu.
    internal List<ActionItem> CardItems(CardActions actions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        var cards = state.SelectedItemIds.Select(state.FindLiveItem).OfType<BoardItem>().ToList();
        var items = new List<ActionItem>();
        if (cards.Count == 0) return items;
        var ids = cards.Select(c => c.Id).ToList();
        if (cards.Count == 1)
            items.Add(new ActionItem { Glyph = G.Link, Title = Tr("연결", "Connect"), Run = () => actions.ConnectFrom(ids[0]) });
        else if (cards.Count == 2)
        {
            string from = state.PrimarySelectedId == ids[1] ? ids[1] : ids[0];
            string to = from == ids[0] ? ids[1] : ids[0];
            items.Add(BoardLinks.Linked(state.Doc, from, to)
                ? new ActionItem { Glyph = G.Link, Title = Tr("연결 끊기", "Disconnect"), Run = () => Apply(BoardLinks.Disconnect(state.Doc, state.Session.Ops, from, to)) }
                : new ActionItem { Glyph = G.Link, Title = Tr("연결", "Connect"), Run = () => Apply(BoardLinks.Connect(state.Doc, state.Session.Ops, from, to, NowMs())) });
            if (BoardCompares.Chosen(state) is (var a, var b))
                items.Add(new ActionItem { Glyph = BoardCardGlyph.Of(BoardItemKind.Compare), Title = Tr("비교 카드로 합치기", "Combine into a compare card"), Run = () => BoardCompares.Combine(state, a, b) });
        }
        items.Add(new ActionItem { Glyph = G.Download, Title = Tr("이미지로 저장", "Save as image"), Run = () => actions.SaveImage(ids) });
        bool anyUnpinned = cards.Any(c => !c.Locked);
        items.Add(new ActionItem { Glyph = G.Pin, Title = anyUnpinned ? Tr("고정", "Pin") : Tr("고정 해제", "Unpin"), Run = () => SetLocked(ids, anyUnpinned) });
        items.Add(new ActionItem { Glyph = G.Chat, Title = Tr("AI에게 보내기", "Send to AI"), Run = () => state.SendToAi(ids) });
        var kinds = Enum.GetValues<LabKind>().Where(k => cards.Any(c => state.Manager.Lab.Takes(k, c))).ToList();
        if (kinds.Count > 0) items.Add(new ActionItem { Glyph = G.Palette, Title = Tr("실험실로 보내기", "Send to Design Lab"), Run = () => OpenLabKinds(kinds, ids) });
        if (anyUnpinned)
        {
            items.Add(new ActionItem { Title = "" });
            items.Add(DeleteItem(actions.Delete));
        }
        return items;
    }

    /// What the card rows hand back to the surface: delete the selection, start connecting from a card, save cards as
    /// an image.
    internal sealed record CardActions(Action Delete, Action<string> ConnectFrom, Action<IReadOnlyList<string>> SaveImage);

    /// A pin comment, a stroke or a stamp: 삭제 alone; a frame's title strip: 이름 바꾸기 over it.
    public void OpenForDelete(Action delete, Action? rename = null)
    {
        ArgumentNullException.ThrowIfNull(delete);
        var items = new List<ActionItem>();
        if (rename is not null) items.Add(new ActionItem { Glyph = G.Pen, Title = Tr("이름 바꾸기", "Rename"), Run = rename });
        items.Add(DeleteItem(delete));
        menu.Open(items);
    }

    /// The empty board at `world`: 붙여넣기 (when the clipboard holds something to place), 실험실 결과 가져오기.
    public void OpenForBoard(Point world, bool canPaste, Action<Point> paste)
    {
        ArgumentNullException.ThrowIfNull(paste);
        var items = new List<ActionItem>();
        if (canPaste) items.Add(new ActionItem { Glyph = G.Paste, Title = Tr("붙여넣기", "Paste"), Run = () => paste(world) });
        items.Add(new ActionItem { Glyph = G.Palette, Title = BoardLabResults.Title, Run = () => labResults.Open(BoardLabResults.Items(state, () => world), null, above: false) });
        menu.Open(items);
    }

    private static ActionItem DeleteItem(Action delete) => new() { Glyph = G.Delete, Title = Tr("삭제", "Delete"), Danger = true, Run = delete };

    /// 실험실로 보내기's next step, at the mouse: the kinds that take one of the cards. The one picked starts with them
    /// and its lab task card is selected and brought into view.
    private void OpenLabKinds(IReadOnlyList<LabKind> kinds, IReadOnlyList<string> ids)
    {
        var items = kinds.Select(k => new ActionItem { Glyph = LabKindText.Glyph(k), Title = LabKindText.Name(k), Run = () => StartLab(k, ids) }).ToList();
        menu.Open(items);
    }

    private void StartLab(LabKind kind, IReadOnlyList<string> ids)
    {
        if (state.Manager.Lab.StartFromCards(state.BoardId, kind, ids) is not { } taskId) return;
        state.RefreshSnapshot();
        state.RequestFocusItem(taskId);
    }

    /// 고정 or 고정 해제 on every card that is not that way yet, in one batch.
    private void SetLocked(IReadOnlyList<string> ids, bool on)
    {
        string batch = BoardOpFactory.NewBatchId();
        var ops = new List<BoardOp>();
        foreach (string id in ids)
            if (state.FindLiveItem(id) is { } item && item.Locked != on) ops.Add(state.Session.Ops.SetField(id, "locked", on, batch));
        Apply(ops);
    }

    private void Apply(IReadOnlyList<BoardOp> ops)
    {
        if (ops.Count > 0) state.ApplyOps(ops);
    }

    private static long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
}
