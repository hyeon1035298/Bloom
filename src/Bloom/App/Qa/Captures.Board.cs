using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Core;
using Bloom.Lab;
using Bloom.Search;
using Bloom.Ui;
using Bloom.Ui.Board;

namespace Bloom.App;

/// `--qa-set board`: a board window off the screen. Two cards selected and the rows their right-click menu shows
/// (board-1-menu), the menu's 연결하기 run, a picture and a text pasted (handed to the paste path, the clipboard left
/// alone), a pin comment moved onto a card, the two cards sent to AI with their work card beside them and the chat open
/// (board-2-board), the chat dragged wider (board-2-wide), one card selected with the chat closed (board-2-one); then a
/// finished Image to Prompt
/// session in the data folder sent from the lab's 보드로 보내기 (board-3-lab), its cards deleted (the frame goes too), and
/// a finished Extract Taste session found in the data folder sent the same way (board-4-taste), and live controls hosted
/// in two cards (board-5-live-*, Captures.BoardLive.cs). What each step did is in board.txt.
internal static partial class Captures
{
    private static async Task BoardScreens(Host host, Launcher w, string dir)
    {
        var log = new StringBuilder();
        bool offscreen = BoardWindow.OffScreenForQa;
        BoardWindow.OffScreenForQa = true;
        try
        {
            string png = Path.Combine(dir, "ref.png");
            SavePng(Dashboard(), png);
            string boardId = host.Boards.Create(Tr("봄 캠페인", "Spring campaign")).Id;
            if (host.OpenBoard(boardId) is not { } window)
            {
                log.AppendLine("board: not opened");
                return;
            }
            for (int i = 0; i < 40 && !window.IsLoaded; i++) await Task.Delay(100);
            var state = window.StateForQa;
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            string imageId = Host.AddImageCard(host.Boards, boardId, png);
            state.RefreshSnapshot();
            var image = state.FindLiveItem(imageId)!;
            var sticky = BoardItem.Create(BoardItemKind.Sticky, now);
            sticky.Sticky!.Text = Tr("로고 크기 확인", "Check the logo size");
            (sticky.X, sticky.Y, sticky.Z) = (image.X + image.W + 160, image.Y + 40, state.NextZ());
            state.ApplyOps([state.Session.Ops.UpsertItem(sticky, BoardOpFactory.NewBatchId())]);

            // the menu for both cards, the sticky right-clicked last
            state.SetSelection([imageId, sticky.Id], sticky.Id);
            var rows = new BoardContextMenu(state).CardItems(new BoardContextMenu.CardActions(() => { }, _ => { }, _ => { }));
            log.AppendLine("menu: " + string.Join(" | ", rows.Select(r => r.Title.Length == 0 ? "(line)" : r.Title)));
            SaveMenu(rows, Path.Combine(dir, "board-1-menu.png"));
            rows.First(r => r.Glyph == G.Link).Run();
            log.AppendLine($"connect: linked {BoardLinks.Linked(state.Doc, imageId, sticky.Id)}, links {state.Doc.Links.Count}");

            // pasted: a picture below the image card, a text below the sticky
            int before = state.Doc.Items.Count(i => i.DeletedAt is null);
            var surface = window.SurfaceForQa;
            surface.Place(new BoardPaste.Content(new BoardPaste.Picture(null, ".png", Dashboard()), null, null), new Point(image.X + (image.W / 2), image.Y + image.H + 220));
            surface.Place(new BoardPaste.Content(null, null, Tr("카피 초안\n봄을 먼저 입는 사람들\n- 첫 줄은 제목이 됩니다", "Copy draft\nThe first to wear spring\n- the first line becomes the title")), new Point(sticky.X + 160, sticky.Y + 360));
            for (int i = 0; i < 40 && state.Doc.Items.Count(x => x.DeletedAt is null) < before + 2; i++) await Task.Delay(100);
            var pasted = state.Doc.Items.Where(i => i.DeletedAt is null).Skip(before).ToList();
            log.AppendLine("paste: " + string.Join(", ", pasted.Select(i => i.Kind + (i.Markdown is { } md ? $" \"{md.Title}\"" : ""))));

            // a pin comment on the empty board, then dropped on the sticky
            var comment = new BoardPinComment { Id = BoardOpFactory.NewId(), X = sticky.X - 80, Y = sticky.Y + 260, Author = state.LocalNick, Text = Tr("여백 조금 더", "A bit more space"), CreatedAt = now };
            state.ApplyOps([state.Session.Ops.UpsertComment(comment, BoardOpFactory.NewBatchId())]);
            state.ApplyOps(BoardCommentMove.Ops(state.Session.Ops, comment, sticky.X + sticky.W - 30, sticky.Y + 20, sticky.Id, BoardOpFactory.NewBatchId()));
            log.AppendLine($"comment: pinned to the sticky {state.Doc.Comments.Single(c => c.Id == comment.Id).TargetItemId == sticky.Id}");

            // both cards sent to AI: the chat opens, their work card stays beside them and clear of it
            state.SendToAi([imageId, sticky.Id]);
            surface.FitToContent();
            await Task.Delay(800);
            log.AppendLine($"send to AI: chat {state.ChatOpen} {state.ChatTab}, cards {state.AiContextIds.Count}, {FloatPlace(window)}");
            Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, "board-2-board.png"));

            // the chat dragged wider (kept in the settings), then closed; one card selected
            window.ChatForQa.ResizeForQa(520);
            await Task.Delay(300);
            log.AppendLine($"chat width: {window.ChatForQa.ActualWidth:0}, kept {Settings.Current.BoardChatWidth:0}, {FloatPlace(window)}");
            Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, "board-2-wide.png"));
            state.SetChatOpen(false);
            state.SetSelection([imageId], imageId);
            await Task.Delay(400);
            log.AppendLine($"one card: {FloatPlace(window)}");
            Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, "board-2-one.png"));
            state.ClearSelection();
            await Task.Delay(100);
            log.AppendLine($"nothing selected: work card {window.WorkCardForQa.Visibility}");

            // a finished Image to Prompt session, sent from the lab bar
            var s = LabStore.New(LabKind.ImagePrompt);
            s.Title = Tr("모니터링 화면 프롬프트", "Monitoring screen prompt");
            new ImagePromptDoc { OneLine = "a calm monitoring dashboard, soft grey cards, one red peak bar", Layers = [new PromptLayer("L0", Tr("배경", "Background"), "pale grey canvas")] }.Save(s);
            SavePng(Dashboard(), Path.Combine(s.Folder, LabStore.OutputsDir, "grid.png"));
            s.Results.Add(new LabResult("prompt", ImagePromptDoc.RelativeFile, 0, null));
            s.Results.Add(new LabResult("grid", Path.Combine(LabStore.OutputsDir, "grid.png"), 0, null));
            s.Status = LabStatus.Done;
            LabStore.Save(s);
            log.AppendLine($"lab list: {BoardLabResults.Items(state, () => new Point(0, 0)).Count} rows");
            var placed = host.SendLabToBoard(s);
            await Task.Delay(800);
            var frame = placed is { Count: > 0 } ? state.Doc.Frames.FirstOrDefault(f => f.Id == placed[0]) : null;
            log.AppendLine($"send to board: {placed?.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "failed"} placed, frame \"{frame?.Title}\"");
            Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, "board-3-lab.png"));

            // every card in the result frame deleted: the frame goes with them
            var inFrame = state.Doc.Items.Where(i => i.DeletedAt is null && frame is not null && i.FrameId == frame.Id).Select(i => i.Id).ToList();
            state.ApplyOps(BoardDeletes.Cards(state.Doc, state.Session.Ops, inFrame, BoardOpFactory.NewBatchId()));
            log.AppendLine($"delete its {inFrame.Count} cards: frame {(state.Doc.Frames.Exists(f => f.Id == frame?.Id) ? "kept" : "gone")}");

            // a finished Extract Taste session put in the data folder beforehand, sent the same way
            if (LabStore.All().FirstOrDefault(x => x.Kind == LabKind.Taste && x.Status == LabStatus.Done) is { } taste)
            {
                var tastePlaced = host.SendLabToBoard(taste);
                await Task.Delay(2000);
                var cards = state.Doc.Items.Where(i => tastePlaced?.Contains(i.Id) == true).ToList();
                log.AppendLine($"taste: {cards.Count} cards, pieces " + string.Join(" | ", cards.Where(c => c.Image?.Caption is not null).Select(c => $"{c.Image!.Caption} {c.W:0}x{c.H:0}")));
                Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, "board-4-taste.png"));
            }

            // live controls in the pasted text's and picture's bodies, the sticky over one of them (board-5-*)
            if (pasted.Find(i => i.Kind == BoardItemKind.Markdown) is { } text && pasted.Find(i => i.Kind == BoardItemKind.Image) is { } picture)
                await BoardLiveLayer(window, dir, log, text.Id, picture.Id, sticky.Id);
            window.Close();
        }
        catch (Exception e)
        {
            log.AppendLine("error: " + e);
        }
        finally
        {
            BoardWindow.CloseAll();
            BoardWindow.OffScreenForQa = offscreen;
            await File.WriteAllTextAsync(Path.Combine(dir, "board.txt"), log.ToString());
        }
    }

    /// The menu's rows drawn as the open menu looks, on the window's colour.
    private static void SaveMenu(IReadOnlyList<ActionItem> rows, string file)
    {
        var card = new PopupMenu().Sample(rows, -1);
        var sheet = new System.Windows.Controls.Grid { Background = Theme.P.Solid };
        card.Margin = new Thickness(16);
        sheet.Children.Add(card);
        sheet.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        sheet.Arrange(new Rect(sheet.DesiredSize));
        Shots.Save(sheet, file);
    }

    /// Where the work card is: shown or not (a picture alone has its line instead), the side of the selected cards it
    /// took, its box, and whether it keeps clear of the chat column.
    private static string FloatPlace(BoardWindow window)
    {
        var card = window.WorkCardForQa;
        if (card.Visibility != Visibility.Visible) return "work card " + card.Visibility;
        var state = window.StateForQa;
        var surface = window.SurfaceForQa;
        Rect sel = Rect.Empty;
        foreach (string id in state.SelectedItemIds)
            if (state.FindLiveItem(id) is { } item) sel.Union(new Rect(item.X, item.Y, item.W, item.H));
        sel = state.Viewport.WorldToScreen(sel);
        var box = new Rect(card.TranslatePoint(new Point(0, 0), surface), card.RenderSize);
        var chat = window.ChatForQa;
        bool clear = !chat.IsVisible || !box.IntersectsWith(new Rect(chat.TranslatePoint(new Point(0, 0), surface), chat.RenderSize));
        string side = box.Left >= sel.Right ? "right" : box.Right <= sel.Left ? "left" : box.Top >= sel.Bottom ? "below" : box.Bottom <= sel.Top ? "above" : "over";
        return $"work card {side} of the selection at {box.Left:0},{box.Top:0} {box.Width:0}x{box.Height:0}, clear of the chat {clear}";
    }
}
