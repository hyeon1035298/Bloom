using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Board.App;
using Bloom.Board.Core;

namespace Bloom.Ui.Board;

/// 연결 from one card's right-click menu: the next card pressed is connected to it (one Ctrl+Z step), or the two
/// are disconnected when a connector already runs between them. A dashed line runs from the card to the pointer
/// meanwhile; a press on no card, the right button or Esc ends it with nothing changed.
internal sealed partial class WpfBoardSurface
{
    private string? connectFrom;
    private Point connectPointer; // screen
    private bool swallowRightUp; // the right press that ended 연결: its release opens no menu

    private bool Connecting => connectFrom is not null;

    /// 연결 pressed outside the board's own menu: the next press on a card links it to this one.
    public void Connect(string itemId) => BeginConnect(itemId);

    private void BeginConnect(string itemId)
    {
        connectFrom = itemId;
        connectPointer = Mouse.GetPosition(this);
        Cursor = Cursors.Cross;
        Focus();
        RequestOverlay();
    }

    /// A press while connecting: it ends 연결 and is not taken as anything else.
    private void FinishConnect(MouseButton button, Point world)
    {
        string from = connectFrom!;
        EndConnect();
        if (button != MouseButton.Left || HitItem(world) is not { } card || card.Id == from) return;
        var doc = state.Doc;
        var ops = BoardLinks.Linked(doc, from, card.Id)
            ? BoardLinks.Disconnect(doc, state.Session.Ops, from, card.Id)
            : BoardLinks.Connect(doc, state.Session.Ops, from, card.Id, NowMs());
        if (ops.Count > 0) state.ApplyOps(ops);
        state.SetSelection([card.Id], card.Id);
    }

    private void EndConnect()
    {
        if (connectFrom is null) return;
        connectFrom = null;
        UpdateCursor();
        RequestOverlay();
    }

    private void MoveConnect(Point screen)
    {
        connectPointer = screen;
        RequestOverlay();
    }

    private void DrawConnecting(DrawingContext dc)
    {
        if (connectFrom is not { } id || state.FindLiveItem(id) is not { } item)
        {
            connectFrom = null;
            return;
        }
        Point centre = WorldToScreen(new Point(item.X + (item.W / 2), item.Y + (item.H / 2)));
        dc.DrawLine(ink.DashPen, centre, connectPointer);
        DrawHintPill(dc, Tr("연결할 카드를 누르세요", "Click a card to connect"), connectPointer);
    }
}
