using System.Collections.Generic;
using System.Linq;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.App;

/// The launcher's 메모 (Mode.Notes): the notes in their order, or those the typed line finds and what keeps the line itself
/// as a new one. The chosen note stands beside the list and is written there (Ui\Launcher\NotePage.cs).
internal sealed partial class Engine
{
    /// How much of a note goes under its title: more than any line shows.
    private const int NoteLineMost = 200;

    /// The id of a note's row.
    internal static string NoteRow(Note n) => "note:" + n.Id;

    /// `written`: the note the keyboard is in, which stays though the line does not find it.
    public List<Section> NotesView(string text, string? written)
    {
        string typed = text.Trim();
        var s = new Section(null);
        var found = Notes.Matching(typed).ToList();
        if (written is not null && !found.Exists(n => n.Id == written) && Notes.Find(written) is { } open) found.Insert(0, open);
        s.Items.AddRange(found.Select(NoteEntry));
        if (typed.Length > 0)
            s.Items.Add(new ResultItem
            {
                Id = "note:new",
                Kind = ItemKind.Command,
                Title = Tr($"메모로 남기기: {typed}", $"Save as note: {typed}"),
                Icon = IconSpec.Of(G.Add),
                PrimaryLabel = Tr("저장", "Save"),
                PreviewKey = "note:new:" + typed,
                Detail = () => TextDetail(typed, Tr("새 메모", "New note")),
                StayOpen = true,
                Run = () => host.Window.NewNote(typed),
            });
        else if (s.Items.Count == 0)
            s.Empty = new EmptyWords(G.Document, Tr("저장된 메모 없음", "No notes yet"), Steps:
                new ActionItem { Title = Tr("새 메모", "New note"), Keys = "Ctrl+N", Glyph = G.Add, StayOpen = true, Run = () => host.Window.NewNote() });
        return [s];
    }

    private ResultItem NoteEntry(Note n)
    {
        string rest = string.Join(" ", n.Body.Select(line => line.Trim()));
        return new ResultItem
        {
            Id = NoteRow(n),
            Kind = ItemKind.Command,
            Title = n.Title,
            Subtitle = rest.Length > 0 ? Clip(rest, NoteLineMost) : null,
            Accessory = Ui.ToolUi.Ago(n.UpdatedAt),
            Icon = IconSpec.Of(n.Pinned ? G.StarFill : G.Document),
            Data = n,
            PrimaryLabel = Tr("편집", "Edit"),
            PrimaryGlyph = G.Pen,
            StayOpen = true,
            Run = host.Window.WriteNote,
            MoreActions = () =>
            [
                new() { Title = n.Pinned ? Tr("고정 해제", "Unpin") : Tr("맨 위에 고정", "Pin to top"), Keys = "Ctrl+D", Glyph = n.Pinned ? G.StarFill : G.Star, StayOpen = true, Run = () => Notes.SetPinned(n, !n.Pinned) },
                // after the menu has given the keyboard back to the launcher
                new() { Title = Tr("창으로 열기", "Open in a Window"), Keys = "Ctrl+Shift+O", Glyph = G.NewWindow, StayOpen = true, Run = () => host.Window.Dispatcher.BeginInvoke(host.Window.MoveToWindow) },
                new() { Title = Tr("휴지통으로 보내기", "Move to Recycle Bin"), Keys = "Ctrl+Delete", Glyph = G.Delete, Group = ActionGroup.Away, StayOpen = true, Run = () => Ui.NotesTool.Delete(n, host.Window.ShowUndo) },
            ],
        };
    }
}
