using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Bloom.Ui;

/// The chips of 작업표시줄 꾸미기's card (TaskbarEditChip): as many as one line holds, the rest behind 더보기, which shows them
/// in place on more lines and then folds them again, as Esc does.
internal sealed class TaskbarEditChips : WrapPanel
{
    private const double Gap = 6;

    /// What the chips of a line may be wider together than they say, each rounded to the screen's pixels.
    private const double Rounding = 4;

    private readonly IReadOnlyList<TaskbarEditChip> chips;
    private readonly TaskbarEditChip more;
    private readonly Action turned;
    private double room;
    private bool open;

    /// `turned`: the rest was shown or folded, which takes another height.
    public TaskbarEditChips(IReadOnlyList<TaskbarEditChip> chips, Action turned)
    {
        this.chips = chips;
        this.turned = turned;
        more = new TaskbarEditChip('\0', "", () => Turn(!open));
        Margin = new Thickness(0, 0, -Gap, -Gap); // each chip has its gap after it, the last of a line too
        foreach (var chip in chips.Append(more))
        {
            chip.Margin = new Thickness(0, 0, Gap, Gap);
            Children.Add(chip);
        }
    }

    /// Shows what a line of `wide` holds, or all of it while it is open.
    public void Fit(double wide)
    {
        room = wide;
        more.Say(More(chips.Count));
        int n = Fitting(chips.Select(c => c.Width + Gap).ToList(), more.Width + Gap, room + Gap - Rounding);
        for (int i = 0; i < chips.Count; i++) chips[i].Visibility = open || i < n ? Visibility.Visible : Visibility.Collapsed;
        more.Say(open ? Tr("접기", "Collapse") : More(chips.Count - n));
        more.Visibility = n < chips.Count ? Visibility.Visible : Visibility.Collapsed;
    }

    /// How many of the chips, as wide as that with the gap after each, one line of `room` holds beside `more`, which it
    /// does without when they all fit.
    internal static int Fitting(IReadOnlyList<double> wide, double more, double room)
    {
        if (wide.Sum() <= room) return wide.Count;
        int n = 0;
        for (double used = more; n < wide.Count && used + wide[n] <= room; n++) used += wide[n];
        return n;
    }

    /// Esc folds what 더보기 has shown.
    public bool ListKey(Key key)
    {
        if (!open || key != Key.Escape || Keyboard.Modifiers != ModifierKeys.None) return false;
        bool within = IsKeyboardFocusWithin;
        Turn(false);
        if (within) more.Focus(); // the chip that had it may be folded away
        return true;
    }

    internal void Turn(bool to)
    {
        open = to;
        Fit(room);
        turned();
    }

    private static string More(int rest) => Tr($"더보기 {rest}", $"More {rest}");
}
