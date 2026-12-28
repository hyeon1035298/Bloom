using System;
using System.Collections.Generic;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// The home's 메모 block: the latest notes (Core\Notes.Ordered's order) as rows, a click opening one in 메모, and 새 메모
/// at the header's end.
internal sealed partial class Engine
{
    /// The latest notes (pinned first, then the newest), each with when it was written; with no notes the
    /// row 새 메모, so a block switched on never goes. A blank note (새 메모's, still open in 메모) is no row.
    private Section NotesBlock(HomeWidget w)
    {
        var s = new Section(Home.Name(w.Key));
        foreach (var n in Latest(Notes.Current.Items, DayList.Limit, out _)) s.Items.Add(HomeNote(n));
        if (s.Items.Count == 0)
            s.Items.Add(new ResultItem
            {
                Id = "note:add",
                Kind = ItemKind.Command,
                Title = NewNoteWords,
                Icon = IconSpec.Of(G.Add, true),
                PrimaryLabel = Tr("만들기", "Create"),
                StayOpen = true,
                Run = NewNote,
            });
        return s;
    }

    private static string NewNoteWords => Tr("새 메모", "New note");

    private void NewNote() => host.Tools.Open("notes", Notes.New().Id); // left empty, 메모 deletes it again

    /// A note as the block's row: its title, and at the end when it was written, after a pin where it is pinned.
    private ResultItem HomeNote(Note n)
    {
        bool pinned = n.Pinned;
        var item = NoteItem(n, "");
        (item.Subtitle, item.Accessory) = (null, WhenShort(n.UpdatedAt));
        item.Tip = pinned ? Tr("고정", "Pinned") : null; // what the pin says; the kept home tells the two apart by it
        item.MoreActions = () => [new ActionItem { Title = NewNoteWords, Glyph = G.Add, StayOpen = true, Run = NewNote }];
        return item;
    }

    /// The first `rows` of the notes with words in Notes.Ordered's order (pinned first, then the newest; a tie keeps the
    /// list's order), and how many have words: one pass with no copy of the list, as the home is drawn again every 300 ms
    /// while 메모 beside it is typed in.
    internal static List<Note> Latest(List<Note> notes, int rows, out int count)
    {
        var top = new List<Note>(rows + 1);
        count = 0;
        foreach (var n in notes)
        {
            if (string.IsNullOrWhiteSpace(n.Text)) continue;
            count++;
            int at = top.Count;
            while (at > 0 && Before(n, top[at - 1])) at--;
            if (at >= rows) continue;
            top.Insert(at, n);
            if (top.Count > rows) top.RemoveAt(rows);
        }
        return top;
    }

    private static bool Before(Note a, Note b) => a.Pinned != b.Pinned ? a.Pinned : a.Updated > b.Updated;
}
