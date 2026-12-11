using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Core;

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

    /// The clipboard's picture, files or text placed at `world` (null: under the pointer when it is over the board,
    /// else the view's centre).
    internal void Paste(Point? world)
    {
        if (disposed || BoardPaste.Read() is not { } content) return;
        Place(content, world ?? PastePoint());
    }

    /// What was read from the clipboard placed at `at` (QA hands it its own, leaving the clipboard alone).
    internal void Place(BoardPaste.Content content, Point at)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (disposed) return;
        if (content.Picture is { } picture) _ = PastePictureAsync(picture, at);
        else if (content.Files is { } files) _ = ImportFilesAsync(files, at);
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
        return ScreenToWorld(new Point(RenderSize.Width * 0.5, RenderSize.Height * 0.5));
    }

    /// The picture saved into the board's assets off the UI thread, then placed as an image card.
    private async Task PastePictureAsync(BoardPaste.Picture picture, Point at)
    {
        string dir = state.BoardDir;
        BoardImage image;
        try
        {
            image = await Task.Run(() => BoardPaste.Store(dir, picture));
        }
        catch (Exception e)
        {
            Log.Error("board paste", e);
            return;
        }
        if (disposed) return;
        var item = BoardItem.Create(BoardItemKind.Image, NowMs());
        item.Image = image;
        (item.W, item.H) = FitSize(image.OriginalWidth, image.OriginalHeight, PastedPictureSide);
        try
        {
            PlacePasted(item, at);
        }
        catch (Exception e)
        {
            Log.Error("board paste", e);
        }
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
