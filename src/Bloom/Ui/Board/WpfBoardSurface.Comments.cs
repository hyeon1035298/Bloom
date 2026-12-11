using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Board.App;
using Bloom.Board.Core;

namespace Bloom.Ui.Board;

/// Pin comments moved like sticky notes: pressed on the pin or the bubble with the Select tool and dragged, they go
/// where they are dropped; on a card they are pinned to it (and move with it), on the empty board to nothing.
internal sealed partial class WpfBoardSurface
{
    private string? movingCommentId; // pressed: moves once the pointer passes DragThreshold
    private string? liftedCommentId; // moving: drawn in the overlay instead of the markup layer

    /// The topmost pin comment under the pointer: its pin (also within CommentHit screen pixels of its point, so it is
    /// still easy to catch zoomed out) or its bubble. One whose card is deleted is not drawn and not hit.
    private BoardPinComment? HitComment(Point screen)
    {
        Point world = ScreenToWorld(screen);
        var comments = state.Doc.Comments;
        for (int i = comments.Count - 1; i >= 0; i--)
        {
            var comment = comments[i];
            if (comment.TargetItemId is { } owner && !liveById.ContainsKey(owner) && state.Doc.Items.Exists(item => item.Id == owner)) continue;
            Point pin = WorldToScreen(new Point(comment.X, comment.Y));
            if ((screen - new Point(pin.X, pin.Y - 12)).Length <= CommentHit
                || BoardMarkupPainter.PinBounds(comment).Contains(world)
                || (BoardMarkupPainter.BubbleBounds(comment) is { } bubble && bubble.Contains(world)))
                return comment;
        }
        return null;
    }

    /// A press on a comment selects it at once; a drag past DragThreshold then moves it.
    private void BeginCommentDrag(BoardPinComment comment, MouseButtonEventArgs e)
    {
        state.SelectComment(comment.Id);
        movingCommentId = comment.Id;
        Begin(DragMode.Comment, e);
    }

    private BoardPinComment? MovingComment() =>
        movingCommentId is { } id ? state.Doc.Comments.Find(c => c.Id == id) : null;

    /// The dragged comment follows the pointer; the card under its pin is lit as where it would be pinned.
    private void DragComment(Point world)
    {
        if (MovingComment() is not { } comment) return;
        moveDelta = world - downWorld;
        if (liftedCommentId is null)
        {
            liftedCommentId = comment.Id;
            sceneDirty = true; // the comment leaves the markup layer for the overlay
        }
        string? target = HitItem(new Point(comment.X + moveDelta.X, comment.Y + moveDelta.Y))?.Id;
        if (target == dropTargetCardId) return;
        dropTargetCardId = target;
        sceneDirty = true; // the card under the pin is drawn lit
    }

    /// The comment's place and card written in one batch (one Ctrl+Z). A click without a drag leaves it as it was.
    private void CommitCommentMove(Point world)
    {
        if (!dragStarted || MovingComment() is not { } comment) return;
        Vector delta = world - downWorld;
        if (delta.LengthSquared < 1e-9) return;
        double x = comment.X + delta.X, y = comment.Y + delta.Y;
        string? target = HitItem(new Point(x, y))?.Id;
        state.ApplyOps(BoardCommentMove.Ops(state.Session.Ops, comment, x, y, target, BoardOpFactory.NewBatchId()));
    }

    /// The comment being dragged, at the drag's offset (in board coordinates, inside the overlay's world transform).
    private void DrawCommentGhost(DrawingContext dc, BoardDoc doc)
    {
        if (liftedCommentId is null || !state.ShowMarkup || MovingComment() is not { } comment) return;
        dc.PushTransform(new TranslateTransform(moveDelta.X, moveDelta.Y));
        try
        {
            markupPainter.DrawPinComment(dc, comment, doc, true, colors);
        }
        catch (Exception e)
        {
            PaintFailed(comment.Id, e);
        }
        finally
        {
            dc.Pop();
        }
    }

    /// Called from ResetDrag: the comment goes back to its layer and the lit card goes dark.
    private void ResetCommentDrag()
    {
        if (movingCommentId is null) return;
        movingCommentId = null;
        liftedCommentId = null;
        dropTargetCardId = null;
        sceneDirty = true;
    }
}
