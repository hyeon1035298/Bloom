using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Bloom.Board.App;
using Bloom.Board.Core;

namespace Bloom.Ui.Board;

/// The two pictures of a 비교 card, its places A (left) and B: taken from two image cards, or one at a time.
internal static class BoardCompares
{
    /// A new card's size: the width, and between which heights it follows the first picture.
    private const double Width = 420, LeastBody = 160, MostBody = 520;

    private const double UsualRatio = 3.0 / 2;

    /// The two image cards chosen, the left one first; null when anything else is.
    public static (BoardItem A, BoardItem B)? Chosen(BoardUiState state)
    {
        if (state.SelectedItemIds.Count != 2) return null;
        List<BoardItem> pictures = [.. state.SelectedItemIds.Select(state.FindLiveItem).OfType<BoardItem>().Where(HasPicture).OrderBy(c => c.X).ThenBy(c => c.Y)];
        return pictures.Count == 2 ? (pictures[0], pictures[1]) : null;
    }

    private static bool HasPicture(BoardItem card) => card is { Kind: BoardItemKind.Image, Image.AssetHash.Length: > 0 };

    /// A 비교 card of the two, to the right of both, which stay as they are: one undo step. It is chosen and in sight.
    public static void Combine(BoardUiState state, BoardItem a, BoardItem b)
    {
        BoardImage first = a.Image!, second = b.Image!;
        double ratio = first.OriginalWidth > 0 && first.OriginalHeight > 0 ? (double)first.OriginalWidth / first.OriginalHeight : UsualRatio;
        var card = BoardItem.Create(BoardItemKind.Compare, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        var compare = card.Compare!;
        (compare.AssetHashA, compare.ExtensionA) = (first.AssetHash, first.Extension);
        (compare.AssetHashB, compare.ExtensionB) = (second.AssetHash, second.Extension);
        card.W = Width;
        card.H = BoardPlacement.CardHeader + Math.Round(Math.Clamp(Width / ratio, LeastBody, MostBody));
        card.X = Math.Max(a.X + a.W, b.X + b.W) + BoardPlacement.Gap;
        card.Y = Math.Min(a.Y, b.Y);
        card.Z = state.NextZ();
        var place = new Rect(card.X, card.Y, card.W, card.H);
        card.FrameId = state.Doc.Frames.FindLast(f => WpfBoardSurface.FrameRect(f).Contains(place))?.Id;
        state.ApplyOps([state.Session.Ops.UpsertItem(card, BoardOpFactory.NewBatchId())]);
        state.SetSelection([card.Id], card.Id);
        if (!BoardPanelKit.Sight(state).Contains(place)) state.RequestFocusItem(card.Id);
    }

    /// The first picture of `content` put in a place of the card (`side`: A or B), copied into the board's assets off the
    /// UI thread.
    public static void Put(BoardUiState state, string cardId, char side, BoardPaste.Content content)
    {
        string dir = state.BoardDir;
        BoardImage? saved = null;
        state.Manager.Expect(state.BoardId, new BoardArrival(Task.Run(() => { saved = Read(dir, content); }), () =>
        {
            if (saved is not { } image)
            {
                state.Tell(Tr("이미지를 넣지 못했습니다. PNG, JPEG, GIF, WebP 파일을 고르세요.", "Could not add the image. Choose a PNG, JPEG, GIF or WebP file."));
                return;
            }
            if (state.FindLiveItem(cardId) is null) return;
            string batch = BoardOpFactory.NewBatchId();
            state.ApplyOps(
            [
                state.Session.Ops.SetField(cardId, "compare.assetHash" + side, image.AssetHash, batch),
                state.Session.Ops.SetField(cardId, "compare.extension" + side, image.Extension, batch),
            ]);
        }));
    }

    private static BoardImage? Read(string boardDir, BoardPaste.Content content) =>
        content.Picture is { } picture ? BoardPaste.Store(boardDir, picture)
        : content.Files?.Select(f => BoardPictureFile.CopyIn(boardDir, f)).FirstOrDefault(i => i is not null);
}
