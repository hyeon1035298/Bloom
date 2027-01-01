using System.Collections.Generic;
using System.Windows.Input;
using Bloom.App;
using Bloom.Search;

namespace Bloom.Ui;

/// Alt+1…9: the first nine rows that run something, in list order, run without moving the selection there first.
/// While Alt is held each of them shows its digit at its end; letting go (or the window losing the focus) hides them.
internal sealed partial class Launcher
{
    private const int NumberedRows = 9;

    private bool numbersShown;

    /// The rows Alt+1…9 run, by their index in `rows` (a heading, a note or a row with nothing to run takes no number).
    private List<int> NumberedRowIndexes()
    {
        var list = new List<int>(NumberedRows);
        for (int i = 0; i < rows.Count && list.Count < NumberedRows; i++)
            if (Numbered(rows[i])) list.Add(i);
        return list;
    }

    /// The chat and the search line's forms take the typed keys as words; every list view takes Alt+digit.
    private bool NumbersApply => Mode is not Mode.Chat and not Mode.Form;

    private void ShowNumbers(bool on)
    {
        past.ShowNumbers(on); // the chat's own, on its panel while that is open
        if (!on && !numbersShown) return;
        on &= NumbersApply;
        numbersShown = on;
        ShowGridNumbers(on);
        var numbered = on ? NumberedRowIndexes() : new List<int>();
        for (int i = 0; i < rows.Count; i++)
        {
            int at = numbered.IndexOf(i);
            rows[i].ShowNumber(at >= 0 ? at + 1 : null);
        }
    }

    private bool renumberQueued;

    /// The list changed while Alt is held (late results, a home block drawn again in place): the digits are given anew
    /// once it settles, from the rows in their new order, so what shows is what Alt+digit runs.
    private void QueueRenumber()
    {
        if (!numbersShown || renumberQueued) return;
        renumberQueued = true;
        Dispatcher.BeginInvoke(() =>
        {
            renumberQueued = false;
            if (numbersShown) ShowNumbers(true);
        }, System.Windows.Threading.DispatcherPriority.ContextIdle);
    }

    /// A row Alt+digit can run: one that runs something and has a place for its key cap (the calculator's card has Enter
    /// and its own copy buttons instead).
    private bool Numbered(Row r) => r.Selectable && r.TakesNumber && r.Item is { Run: not null };

    /// QA: the digits shown (or not) without a real Alt.
    public int ShowNumbersForQa(bool on)
    {
        ShowNumbers(on);
        return on ? NumberedRowIndexes().Count : 0;
    }

    private static bool IsAlt(Key key) => key is Key.LeftAlt or Key.RightAlt;

    /// Alt+digit: runs that row. True when the key was Alt+1…9 here (a digit with no row is swallowed too).
    private bool RunNumbered(Key key)
    {
        if (past.IsOpen && key is >= Key.D1 and <= Key.D9)
        {
            past.RunNumber(key - Key.D1 + 1);
            return true;
        }
        if (key is < Key.D1 or > Key.D9 || !NumbersApply) return false;
        if (FilesOnTheirWay) return true; // as Enter: the rows are the last line's, or of the view before
        var numbered = NumberedRowIndexes();
        int n = key - Key.D1;
        if (grids.Count > 0)
        {
            ShowNumbers(false);
            RunNumberedCell(n);
            return true;
        }
        if (n >= numbered.Count) return true;
        ShowNumbers(false);
        Select(numbered[n], false);
        RunSelected(null);
        return true;
    }
}
