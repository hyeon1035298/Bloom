using System.Collections.Generic;
using System.Threading.Tasks;
using Bloom.Ai;
using Bloom.Search;

namespace Bloom.Ui;

/// A T3 thread's menu (its ⋯, a right-click on its row, the ⋯ in its bar): 이름 바꾸기 (in place, on its row), 고정,
/// 정리, 보관, T3에서 열기. Each change is T3's own (T3Chats.Rename, Organize); a note says when one didn't go.
internal sealed partial class ChatWindow
{
    private string? t3Renaming;

    /// Segoe Fluent's "Archive" box and "Unpin".
    private const char ArchiveGlyph = '\uE7B8', UnpinGlyph = '\uE77A';

    private List<ActionItem> T3Actions(T3Row row)
    {
        var list = new List<ActionItem>
        {
            new() { Title = Tr("이름 바꾸기", "Rename"), Glyph = Rename, Run = () => StartT3Rename(row) },
            row.Pinned
                ? new() { Title = Tr("고정 해제", "Unpin"), Glyph = UnpinGlyph, Run = () => _ = OrganizeT3(row, "unpin") }
                : new() { Title = Tr("고정", "Pin"), Glyph = G.Pin, Run = () => _ = OrganizeT3(row, "pin") },
            row.Settled
                ? new() { Title = Tr("정리 해제", "Unsettle"), Glyph = Out, Run = () => _ = OrganizeT3(row, "unsettle") }
                : new() { Title = Tr("정리", "Settle"), Glyph = G.Done, Run = () => _ = OrganizeT3(row, "settle") },
            new() { Title = Tr("보관", "Archive"), Glyph = ArchiveGlyph, Run = () => _ = OrganizeT3(row, "archive") },
            new() { Title = "" },
            new()
            {
                Title = Tr("T3에서 열기", "Open in T3"),
                Glyph = G.NewWindow,
                Run = () =>
                {
                    if (!T3Threads.OpenThread(row.Id)) ShowToast(Tr("T3를 열지 못했습니다", "Could not open T3"));
                },
            },
        };
        return list;
    }

    private async Task OrganizeT3(T3Row row, string action)
    {
        var sent = await T3.Organize(row.Id, action);
        if (!sent.Ok) ShowToast(T3Chats.ManageNote(sent));
        else if (sent.How == "settle-later") ShowToast(Tr("지금 답변이 끝나면 정리됩니다", "Settles when the current turn ends"));
        else if (action == "archive") ShowToast(Tr("보관했습니다. T3에서 되돌릴 수 있습니다", "Archived. You can restore it in T3"));
        if (thread.T3?.ThreadId == row.Id) Header();
    }

    private void StartT3Rename(T3Row row)
    {
        t3Renaming = row.Id;
        BuildList();
    }

    /// The name of a T3 thread being changed on its row: Enter keeps it (T3 is asked), Esc or an empty name leaves it.
    private NameBox T3RenameBox(T3Row row, string name)
    {
        var box = new NameBox(name, T3NameMost, (keep, typed) =>
        {
            renaming = null;
            t3Renaming = null;
            string title = typed.Trim();
            BuildList();
            if (keep && title.Length > 0 && title != name) _ = RenameT3(row, title);
        });
        renaming = box.Box; // the list isn't drawn again while it is typed in
        return box;
    }

    /// A thread's name is this long at most.
    private const int T3NameMost = 120;

    private async Task RenameT3(T3Row row, string title)
    {
        var sent = await T3.Rename(row.Id, title);
        if (!sent.Ok) ShowToast(T3Chats.ManageNote(sent));
        if (thread.T3?.ThreadId == row.Id) Header();
    }

    public void CaptureT3MenuForQa(T3Row row, string file)
    {
        menu.Open(T3Actions(row), title);
        menu.Capture(file);
        menu.Close();
    }
}
