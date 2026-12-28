using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using Bloom.Board.App;
using Bloom.Board.Core;

namespace Bloom.Ui.Board;

/// Ctrl+V and the menu's 붙여넣기: what the clipboard holds placed on the board.
internal sealed partial class WpfBoardSurface
{
    /// A pasted picture's longer side, the same as a dropped one's.
    private const double PastedPictureSide = 360;

    /// A Markdown note's size, placed with the tool or pasted as text.
    private const double NoteWidth = 320, NoteHeight = 240;

    /// True when the clipboard holds a picture, files or text.
    internal static bool CanPaste() => BoardPaste.CanPaste();

    /// The clipboard's picture, files or text placed at `world` (null: under the pointer when it is over the board, in a
    /// panel's place for a picture when it is over that, else the view's centre).
    internal void Paste(Point? world)
    {
        if (disposed) return;
        // The pointer can be over another board while this one has the keyboard.
        if (world is null && BoardPicturePlace.Under() is { } place && Window.GetWindow(this) is { } owner && Window.GetWindow(place) == owner)
        {
            place.Paste();
            return;
        }
        if (BoardPaste.Read() is not { } content) return;
        Place(content, world ?? PastePoint());
    }

    /// Files placed as cards in the middle of the view, as dropped ones are where they fall.
    public void AddFiles(IReadOnlyList<string> paths) => ImportFiles(paths, Middle());

    /// Files or a picture still being copied in belong to this board: it is not closed before `place` has put their
    /// cards on it, even when another board is shown meanwhile.
    private void TakeIn(Task copying, Action place) => state.Manager.Expect(state.BoardId, new BoardArrival(copying, place));

    /// A sticky note in the middle of the view, open for writing.
    public void AddNote() => PlaceCard(BoardItemKind.Sticky, Middle());

    /// What was read from the clipboard placed at `at` (QA hands it its own, leaving the clipboard alone).
    internal void Place(BoardPaste.Content content, Point at)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (disposed) return;
        if (content.Picture is { } picture) PastePicture(picture, at);
        else if (content.Files is { } files) ImportFiles(files, at);
        else if (content.Text is { } text && BoardPasteText.Split(text) is { } note)
        {
            var item = BoardItem.Create(BoardItemKind.Markdown, NowMs());
            item.W = NoteWidth;
            item.H = NoteHeight;
            item.Markdown!.Title = note.Title;
            item.Markdown.Text = note.Body;
            PlacePasted(item, at);
        }
    }

    /// Under the pointer when it is over the board, else the middle of the view.
    private Point PastePoint()
    {
        Point pointer = Mouse.GetPosition(this);
        if (IsMouseOver && new Rect(RenderSize).Contains(pointer)) return ScreenToWorld(pointer);
        return Middle();
    }

    private Point Middle() => ScreenToWorld(new Point(RenderSize.Width * 0.5, RenderSize.Height * 0.5));

    /// The picture saved into the board's assets off the UI thread, then placed as an image card, also when the board is
    /// no longer the one shown.
    private void PastePicture(BoardPaste.Picture picture, Point at)
    {
        string dir = state.BoardDir;
        BoardImage? saved = null;
        TakeIn(Task.Run(() => { saved = BoardPaste.Store(dir, picture); }), () =>
        {
            if (saved is not { } image)
            {
                state.Tell(Tr("이미지를 붙여넣지 못했습니다.", "Could not paste the image."));
                return;
            }
            var item = BoardItem.Create(BoardItemKind.Image, NowMs());
            item.Image = image;
            (item.W, item.H) = FitSize(image.OriginalWidth, image.OriginalHeight, PastedPictureSide);
            PlacePasted(item, at);
        });
    }

    /// The card centred on `at`, on top, in the frame under that point; one Ctrl+Z step, and it becomes the selection.
    private void PlacePasted(BoardItem item, Point at)
    {
        item.X = at.X - (item.W * 0.5);
        item.Y = at.Y - (item.H * 0.5);
        item.Z = state.NextZ();
        item.FrameId = FrameAt(at)?.Id;
        state.ApplyOps([state.Session.Ops.UpsertItem(item, BoardOpFactory.NewBatchId())]);
        state.SetSelection([item.Id], item.Id);
    }
}
