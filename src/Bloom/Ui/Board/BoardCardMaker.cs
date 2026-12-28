using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Board.Core;
using Bloom.Board.Design;
using Bloom.Core;
using Microsoft.Win32;

namespace Bloom.Ui.Board;

/// Makes the cards the 카드 drawer offers, each in the middle of the view and selected.
internal sealed class BoardCardMaker(BoardUiState state)
{
    /// A picture's card is at most this wide or tall.
    private const double PictureMax = 480;

    private const double PictureGap = 24;

    /// The board point in the middle of the view.
    public Point Center() => state.Viewport.ScreenToWorld(new Point(state.ViewSize.Width * 0.5, state.ViewSize.Height * 0.5));

    public void ColorToken()
    {
        Color seed = Theme.P.Accent.Color;
        TonalScale scale = TonalScale.FromSeed(seed);
        var item = Card(BoardItemKind.ColorToken, 340, 160);
        item.ColorToken!.SourceMode = ColorSourceMode.Seed;
        item.ColorToken.SeedHex = Hex(seed);
        item.ColorToken.PaletteHex = scale.Stops.Select(s => Hex(s.Color)).ToList();
        item.ColorToken.SelectedPair = new BoardColorPair
        {
            FgHex = item.ColorToken.PaletteHex[1],
            BgHex = item.ColorToken.PaletteHex[7],
        };
        Put(item);
    }

    public void Typo()
    {
        var item = Card(BoardItemKind.Typo, 340, 150);
        item.Typo!.FontFamily = "Segoe UI";
        item.Typo.SampleText = Tr("가나다 ABC 123", "The quick brown fox 123");
        item.Typo.FontSize = 30;
        item.Typo.LineHeight = 1.4;
        Put(item);
    }

    /// A Markdown card with its words opened for writing.
    public void Markdown()
    {
        var item = Card(BoardItemKind.Markdown, 340, 220);
        item.Markdown!.Title = Tr("새 노트", "New note");
        item.Markdown.Text = Tr("- 메모 내용", "- Write notes here.");
        Put(item);
        state.RequestEditItem(item.Id);
    }

    /// Two image cards chosen go into it; otherwise it is empty and its work card takes the pictures.
    public void Compare()
    {
        if (BoardCompares.Chosen(state) is (var a, var b))
        {
            BoardCompares.Combine(state, a, b);
            return;
        }
        var item = Card(BoardItemKind.Compare, 420, 280);
        item.Compare!.Mode = CompareMode.Split;
        item.Compare.SplitRatio = 0.5;
        Put(item);
    }

    public void Frame()
    {
        const double W = 680, H = 440;
        Point center = Center();
        var frame = new BoardFrame
        {
            Id = BoardOpFactory.NewId(),
            Title = Tr("새 프레임", "New frame"),
            W = W,
            H = H,
            X = center.X - (W / 2),
            Y = center.Y - (H / 2),
            CreatedAt = Now(),
        };
        state.ApplyOps([state.Session.Ops.UpsertFrame(frame, BoardOpFactory.NewBatchId())]);
        state.SelectFrame(frame.Id);
        state.RequestEditFrame(frame.Id);
    }

    /// The picture files the user picks; none when it is called off.
    public static IReadOnlyList<string> AskPictures(bool several)
    {
        var dialog = new OpenFileDialog
        {
            Title = Tr("이미지 파일 추가", "Add image file"),
            Filter = Tr("이미지 파일|*.png;*.jpg;*.jpeg;*.webp;*.gif;*.bmp|모든 파일|*.*", "Image files|*.png;*.jpg;*.jpeg;*.webp;*.gif;*.bmp|All files|*.*"),
            Multiselect = several,
        };
        return dialog.ShowDialog() == true ? dialog.FileNames : [];
    }

    /// Asks for picture files and lays them out in a row from the middle of the view.
    public void PictureFiles()
    {
        string batch = BoardOpFactory.NewBatchId();
        var ops = new List<BoardOp>();
        var ids = new List<string>();
        double along = 0;
        foreach (string path in AskPictures(several: true))
        {
            try
            {
                string ext = BoardAssets.NormalizeExtension(Path.GetExtension(path));
                string sha = BoardAssets.CopyIn(state.BoardDir, path, ext, out _);
                (int w, int h) = PictureSize(path);
                double scale = Math.Max(w, h) > PictureMax ? PictureMax / Math.Max(w, h) : 1.0;
                var item = Card(BoardItemKind.Image, Math.Max(140, Math.Round(w * scale)), Math.Max(100, Math.Round(h * scale)));
                item.X += along;
                item.Z += ops.Count;
                item.Image!.AssetHash = sha;
                item.Image.Extension = ext;
                item.Image.OriginalWidth = w;
                item.Image.OriginalHeight = h;
                item.Image.PaletteHex = BoardImagePalette.Of(BoardAssets.AssetPath(state.BoardDir, sha, ext));
                ops.Add(state.Session.Ops.UpsertItem(item, batch));
                ids.Add(item.Id);
                along += item.W + PictureGap;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or BoardFileTooLargeException)
            {
                Log.Error("board add image", e);
            }
        }
        if (ops.Count == 0) return;
        state.ApplyOps(ops);
        state.SetSelection(ids, ids[^1]);
    }

    private BoardItem Card(BoardItemKind kind, double w, double h)
    {
        var item = BoardItem.Create(kind, Now());
        Point center = Center();
        item.W = w;
        item.H = h;
        item.X = center.X - (w / 2);
        item.Y = center.Y - (h / 2);
        item.Z = state.NextZ();
        return item;
    }

    private void Put(BoardItem item)
    {
        state.ApplyOps([state.Session.Ops.UpsertItem(item, BoardOpFactory.NewBatchId())]);
        state.SetSelection([item.Id], item.Id);
    }

    private static long Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    private static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    /// The picture's size in pixels, read without decoding it; a middling one when it cannot be read.
    private static (int Width, int Height) PictureSize(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            if (decoder.Frames.Count > 0 && decoder.Frames[0].PixelWidth > 0 && decoder.Frames[0].PixelHeight > 0)
                return (decoder.Frames[0].PixelWidth, decoder.Frames[0].PixelHeight);
        }
        catch (Exception e) when (e is IOException or NotSupportedException or InvalidOperationException)
        {
            Log.Error("board image size", e);
        }
        return (360, 240);
    }
}
