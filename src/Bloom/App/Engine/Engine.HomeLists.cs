using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

internal sealed partial class Engine
{
    /// The same actions above the list in a drawer picture as on the home itself. A list that has nothing yet
    /// offers its first item as a row instead, so Enter can still make it.
    private void ListOnHome(string key, Section s)
    {
        if (key == "boards" && s.Items.Count > 1) s.Items.RemoveAll(i => i.Id == "board:new");
        s.Choice = key switch
        {
            "notes" when s.Items[0].Id != "note:add" => () => Section2.Adder(NewNoteWords, Tr("새 메모 쓰기", "Write a new note"), NewNote),
            "boards" when s.Items[0].Id != "board:new" => () => Section2.Adder(Tr("새 보드", "New board"), Tr("새 보드 만들기", "Create new board"), () => host.CreateAndOpenBoard(null)),
            "recentfiles" => () => Section2.Adder(Tr("폴더 열기", "Open folder"), RecentFiles.Folder, () => Launch.Open(RecentFiles.Folder), G.Folder),
            "clipboard" => () => Section2.Adder(Tr("모두 보기", "Show all"), Tr("Ctrl Alt V 전체", "Ctrl Alt V All"), () => host.OpenView(Mode.Clipboard), G.Copy),
            "threads" => () => Section2.Adder(Tr("새 대화", "New chat"), Tr("새 대화", "New chat"), () => host.OpenChat(null)),
            _ => null,
        };
        DayList.Bind(s, key == "notes");
    }
}
