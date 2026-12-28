using System.Windows;
using System.Windows.Input;

namespace Bloom.Ui.Board;

/// The keyboard on a row of words of which one is chosen (BoardWordSwitch): Tab stops at the chosen one
/// alone, and ← → choose the next.
internal static class WordStops
{
    /// `held`: the keyboard is in the row, and goes along with the choice.
    public static void Put(FrameworkElement word, bool chosen, bool held)
    {
        KeyboardNavigation.SetIsTabStop(word, chosen);
        if (chosen && held) word.Focus();
    }

    /// The word that a press of ← or → leads to from the one at `at`, of `count`; -1 where there is none. Either key is
    /// taken, so that at an end it does nothing else.
    public static int Next(KeyEventArgs e, int at, int count)
    {
        if (e.Handled || e.Key is not (Key.Left or Key.Right) || Keyboard.Modifiers != ModifierKeys.None) return -1;
        e.Handled = true;
        int next = at + (e.Key == Key.Right ? 1 : -1);
        return next < count ? next : -1;
    }
}
