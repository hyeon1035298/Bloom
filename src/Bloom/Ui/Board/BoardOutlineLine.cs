using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Media;
using Bloom.Board.Core;

namespace Bloom.Ui.Board;

internal enum BoardOutlineKind
{
    /// The title over a group of lines.
    Section,
    Overview,
    Frame,
    Card,
    Task,
}

/// One line of the outline as it reads: two outlines with equal lines look the same, so an unchanged one is not built
/// again. `Id`: the card or frame it stands for. `Picture`: the image card's file. `Tint`: the colour of a frame's tag,
/// a note or a task's dot. `Colours`: a colour card's, as hex values in a row.
internal sealed record BoardOutlineLine(
    BoardOutlineKind Kind,
    string Id,
    string Title,
    string Tail = "",
    bool Nested = false,
    BoardItemKind? CardKind = null,
    (string Hash, string Extension)? Picture = null,
    Color? Tint = null,
    string Colours = "")
{
    /// The whole board: the overview document, each frame with its cards under it, the cards in no frame, the AI's tasks.
    public static List<BoardOutlineLine> Of(BoardDoc doc)
    {
        var lines = new List<BoardOutlineLine> { new(BoardOutlineKind.Overview, "", Tr("개요 문서", "Overview document")) };
        var live = doc.Items.Where(i => i.DeletedAt is null).ToList();
        var cards = live.Where(i => i.Kind != BoardItemKind.AiTask).ToList();
        var tasks = live.Where(i => i.Kind == BoardItemKind.AiTask).ToList();
        var frames = doc.Frames.Select(f => f.Id).ToHashSet();

        if (doc.Frames.Count > 0) lines.Add(Section(Tr("프레임", "Frames"), doc.Frames.Count));
        foreach (var frame in doc.Frames)
        {
            var inside = cards.Where(i => i.FrameId == frame.Id).ToList();
            string name = string.IsNullOrWhiteSpace(frame.Title) ? Tr("이름 없는 프레임", "Untitled frame") : frame.Title;
            Color? tag = string.IsNullOrWhiteSpace(frame.ColorTag) ? null : BoardPaintKit.Parse(frame.ColorTag, Theme.P.Accent.Color);
            lines.Add(new(BoardOutlineKind.Frame, frame.Id, name, inside.Count > 0 ? Number(inside.Count) : "", Tint: tag));
            lines.AddRange(inside.Select(i => Card(i, nested: true, full: true)));
        }

        var loose = cards.Where(i => string.IsNullOrEmpty(i.FrameId) || !frames.Contains(i.FrameId)).ToList();
        if (loose.Count > 0) lines.Add(Section(Tr("카드", "Cards"), loose.Count));
        lines.AddRange(loose.Select(i => Card(i, nested: false, full: true)));

        if (tasks.Count > 0) lines.Add(Section(Tr("AI 작업", "AI tasks"), tasks.Count));
        lines.AddRange(tasks.Select(Task));
        return lines;
    }

    private static BoardOutlineLine Section(string title, int count) => new(BoardOutlineKind.Section, title, title, Number(count));

    /// One card's line.
    public static BoardOutlineLine Card(BoardItem item, bool nested = false, bool full = false)
    {
        string name = item.Image?.Caption?.Trim() is { Length: > 0 } caption ? caption : BoardPanelKit.CardLabel(item, full);
        string kind = BoardPanelKit.KindWord(item.Kind);
        return new(BoardOutlineKind.Card, item.Id, name,
            name == kind || name == BoardPanelKit.KindLabel(item.Kind) ? "" : kind, // a card with no words of its own is called by its kind already
            nested,
            item.Kind,
            item.Image is { } image ? (image.AssetHash, image.Extension) : null,
            item.Sticky is { } note ? BoardInks.Tint(note.ColorSlot) : null,
            item.ColorToken is { } token ? string.Join(' ', token.PaletteHex.Count > 0 ? token.PaletteHex : [token.SeedHex]) : "");
    }

    private static BoardOutlineLine Task(BoardItem item)
    {
        AiTaskStatus status = item.AiTask?.Status ?? AiTaskStatus.Running;
        string name = string.IsNullOrWhiteSpace(item.AiTask?.Summary) ? Tr("AI 작업", "AI task") : item.AiTask.Summary;
        return new(BoardOutlineKind.Task, item.Id, name, BoardTaskState.Word(status), Tint: BoardTaskState.Tint(status, BoardCanvasColors.FromTheme()));
    }

    private static string Number(int count) => count.ToString(CultureInfo.CurrentCulture);
}
