using System.Collections.Generic;
using System.Windows.Input;
using Bloom.App;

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
            if (rows[i].Selectable && rows[i].Item?.Run is not null) list.Add(i);
        return list;
    }

    /// The chat and the search line's forms take the typed keys as words; every list view takes Alt+digit.
    private bool NumbersApply => Mode is not Mode.Chat and not Mode.Form;

    private void ShowNumbers(bool on)
    {
        if (!on && !numbersShown) return;
        on &= NumbersApply;
        numbersShown = on;
        var numbered = on ? NumberedRowIndexes() : new List<int>();
        for (int i = 0; i < rows.Count; i++)
        {
            int at = numbered.IndexOf(i);
            rows[i].ShowNumber(at >= 0 ? at + 1 : null);
        }
    }

    private static bool IsAlt(Key key) => key is Key.LeftAlt or Key.RightAlt;

    /// Alt+digit: runs that row. True when the key was Alt+1…9 here (a digit with no row is swallowed too).
    private bool RunNumbered(Key key)
    {
        if (key is < Key.D1 or > Key.D9 || !NumbersApply) return false;
        var numbered = NumberedRowIndexes();
        int n = key - Key.D1;
        if (n >= numbered.Count) return true;
        ShowNumbers(false);
        Select(numbered[n], false);
        RunSelected(null);
        return true;
    }
}
