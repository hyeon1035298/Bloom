using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.Ai;
using Bloom.Search;

namespace Bloom.Ui;

/// The one folder picker, for a new conversation in quick AI and the chat window and for T3에서 이어 하기: T3's projects,
/// the last used first, and 폴더 없이 under a line. A press, a digit or Enter chooses and closes at once; Esc or a click
/// outside leaves the folder as it was. `now`: the folder in use (a project's id or T3Chats.ScratchKey, null before T3
/// has answered); `pick` takes the chosen one, null for 폴더 없이.
internal sealed class FolderMenu(T3Chats chats, Func<string?> now, Func<bool> current, Action<string?> pick, Action focus)
{
    private const double Width = 372, Glyph = 15;

    /// More folders than this scroll.
    private const int MostRows = 7;

    private readonly PickerPopup popup = new(PickerKind.Folder);
    private readonly PickerField search = new(Tr("폴더 찾기", "Find a folder"));
    private readonly StackPanel folders = new(), foot = new();
    private readonly List<(PickerRow Row, string? Project)> rows = new();
    private ScrollViewer list = null!;
    private int index;
    private bool reading, failed;

    public bool IsOpen => popup.IsOpen;

    public event Action<FolderMenu>? Ended;

    public async Task Open(PickerPlace place)
    {
        if (!current() || !place.Anchor.IsLoaded || !chats.Present)
        {
            Ended?.Invoke(this);
            return;
        }
        popup.Closed += () => Ended?.Invoke(this);
        reading = chats.Projects.Count == 0;
        popup.Open(Build(), place, search.Input);
        string shown = Listed();
        try
        {
            bool read = await chats.EnsureProjects();
            if (!IsOpen) return;
            if (!current())
            {
                Close();
                return;
            }
            failed = !read && chats.Projects.Count == 0;
            if (!reading && Listed() == shown) return; // the same folders: the row one may have moved to stays chosen
            reading = false;
            Paint();
            popup.Refit();
        }
        catch (OperationCanceledException) { Close(); }
    }

    /// What the list shows, to tell whether a fresh read changed it.
    private string Listed() => now() + "\n" + string.Join("\n", chats.ProjectOrder().Select(p => p.Id + "\t" + p.Title + "\t" + p.Root));

    /// The folder a conversation works in, as its chip says it; empty before T3 has answered.
    public static string NameOf(T3Chats chats, ChatThread t) => chats.ProjectKey(t) switch
    {
        T3Chats.ScratchKey => Tr("폴더 없이", "No folder"),
        null => "",
        var key => chats.Projects.FirstOrDefault(p => p.Id == key)?.Title ?? Tr("다른 폴더", "Other Folders"),
    };

    public void Close() => popup.Close();

    internal SmoothBorder Build()
    {
        search.Changed = () =>
        {
            Paint();
            list.ScrollToTop();
        };
        search.Digit = Choose;
        list = PickerSpace.Scroller(folders);
        list.MaxHeight = MostRows * (PickerSpace.Row + PickerSpace.RowGap);
        search.Margin = new Thickness(0, 0, 0, PickerSpace.HeadGap);
        var all = new StackPanel { Margin = new Thickness(PickerSpace.Side, PickerSpace.Top, PickerSpace.Side, PickerSpace.Bottom - PickerSpace.RowGap) };
        all.Children.Add(search);
        all.Children.Add(list);
        all.Children.Add(foot);
        KeyboardNavigation.SetTabNavigation(all, KeyboardNavigationMode.Cycle);
        all.PreviewKeyDown += (_, e) =>
        {
            if (HandleKey(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers)) e.Handled = true;
        };
        Paint();
        return MenuCard.Make(all, new Thickness(0), width: Width);
    }

    /// Keystrokes in a popup can arrive via the owner window or the popup's own text box.
    public bool HandleKey(Key key, ModifierKeys modifiers)
    {
        if (!IsOpen) return false;
        if (key == Key.Escape) Leave();
        else if (key == Key.Enter)
        {
            if (index >= 0) Take(rows[index].Project);
        }
        else if (key is Key.Up or Key.Down)
        {
            index = MenuSelection.Step(index, rows.Count, key == Key.Down);
            PaintCursor();
            rows[index].Row.BringIntoView();
            if (rows.Exists(r => r.Row.IsKeyboardFocused)) rows[index].Row.Focus(); // reached by Tab: the keyboard goes on with the mark
        }
        else if (modifiers == ModifierKeys.Control && key is >= Key.D1 and <= Key.D9) Choose(key - Key.D0);
        else return false;
        return true;
    }

    /// The folder with the digit `n` beside it.
    private bool Choose(int n)
    {
        if (n > rows.Count - 1) return false; // the last row, 폴더 없이, has none
        Take(rows[n - 1].Project);
        return true;
    }

    private void Take(string? project)
    {
        // a folder can leave T3 while the list is open
        bool there = current() && (project is null || chats.Projects.Any(p => p.Id == project));
        Leave();
        if (there) pick(project);
    }

    private void Leave()
    {
        Close();
        focus();
    }

    private void Paint()
    {
        folders.Children.Clear();
        foot.Children.Clear();
        rows.Clear();
        string q = search.Text;
        string? here = now();
        bool Match(string? words) => words?.Contains(q, StringComparison.OrdinalIgnoreCase) == true;
        foreach (var p in chats.ProjectOrder().Where(p => Match(p.Title) || Match(p.Root)))
        {
            var row = Row(G.Folder, p.Title, p.Root ?? "", p.Id == here, p.Id);
            row.End(PickerSpace.Digit(rows.Count - 1));
            row.ToolTip = About(p);
            folders.Children.Add(row);
        }
        if (rows.Count == 0) folders.Children.Add(Said());
        foot.Children.Add(new Border { Height = 1, Background = Theme.P.Line, Margin = new Thickness(PickerSpace.HeadPad, 6, PickerSpace.HeadPad, 8) });
        foot.Children.Add(Row(G.Chat, Tr("폴더 없이", "No folder"), Tr("빈 작업 공간", "Empty workspace"), here == T3Chats.ScratchKey, null));
        // a search that finds nothing must not choose 폴더 없이 by Enter
        index = q.Length > 0 && rows.Count == 1 ? -1 : q.Length > 0 ? 0 : Math.Max(0, rows.FindIndex(r => (r.Project ?? T3Chats.ScratchKey) == here));
        PaintCursor();
    }

    private PickerRow Row(char glyph, string name, string about, bool here, string? project)
    {
        var row = new PickerRow(Theme.Glyph(glyph, Glyph, Theme.P.TextDim), name, () => Take(project), about);
        if (here) row.End(PickerSpace.Note(Tr("지금", "Now")));
        int at = rows.Count;
        row.GotKeyboardFocus += (_, _) => // Tab: Enter takes the row it is on
        {
            index = at;
            PaintCursor();
        };
        rows.Add((row, project));
        return row;
    }

    /// The whole path, and how many conversations T3 has there.
    private string About(T3Project p)
    {
        int count = chats.Rows.Count(x => x.ProjectId == p.Id);
        string threads = count switch
        {
            0 => "",
            1 => "\n" + Tr("스레드 1개", "1 thread"),
            _ => "\n" + Tr($"스레드 {count}개", $"{count} threads"),
        };
        return p.Title + "\n" + p.Root + threads;
    }

    /// In the folders' place: T3 is being read, was not reached, or has none (of this name).
    private TextBlock Said()
    {
        string text = reading ? Tr("T3의 폴더를 읽는 중…", "Loading folders from T3…") : failed ? T3Session.UnreachedNote : Tr("결과 없음", "No results");
        var words = PickerSpace.Note(text);
        words.TextWrapping = TextWrapping.Wrap;
        words.Margin = new Thickness(PickerSpace.RowPad, 9, PickerSpace.RowPad, 9);
        return words;
    }

    private void PaintCursor()
    {
        for (int i = 0; i < rows.Count; i++) rows[i].Row.Chosen = i == index;
    }
}
