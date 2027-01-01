using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// Rows under each other of which one is chosen, and its ground goes to the next one chosen by the pointer. At rest the
/// chosen row paints its own ground, with whatever it has under the pointer, pressed or dragged; on the way the plate
/// behind the rows is that ground. The rows can be made anew at any time: the list knows the choice by its key.
internal sealed class ChoiceList : StackPanel
{
    private readonly ChoicePlate plate;
    private SmoothBorder? chosen;
    private object? key, drawn; // the choice, and the one last drawn: null while there is none, or it was out of sight
    private bool travels;

    public ChoiceList()
    {
        plate = new ChoicePlate { Landed = SetDown };
        IsVisibleChanged += (_, _) =>
        {
            // Out of sight: what is chosen meanwhile was not seen to come from anywhere. Back in sight the choice is
            // drawn as the one to come from, which a list that is still valid would not do by itself.
            if (IsVisible) InvalidateVisual();
            else drawn = null;
        };
    }

    internal SmoothBorder? Chosen => chosen;

    internal bool Moving => plate.Moving;

    /// `row` is the chosen one (null: none is), and `of` what it stands for. The same thing in another row or another
    /// place is no new choice, so its ground goes along at once.
    public void Choose(SmoothBorder? row, object? of)
    {
        if (chosen is not null)
        {
            SetDown();
            chosen.MouseEnter -= Lit;
            chosen.MouseLeave -= Lit;
        }
        chosen = row;
        key = row is null ? null : of;
        if (row is not null)
        {
            row.MouseEnter += Lit;
            row.MouseLeave += Lit;
        }
        InvalidateVisual();
    }

    /// A ground on its way takes the colour the row has under the pointer.
    private void Lit(object sender, MouseEventArgs e)
    {
        if (Moving) InvalidateVisual();
    }

    private void SetDown()
    {
        if (chosen is not null) chosen.GroundAway = false;
    }

    /// The rows may have moved in a list as large as before, which draws nothing by itself.
    protected override Size ArrangeOverride(Size arrangeSize)
    {
        var size = base.ArrangeOverride(arrangeSize);
        InvalidateVisual();
        return size;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (!Equals(key, drawn)) travels = drawn is not null && Motion.ByPointer;
        else if (!Moving) travels = false;
        drawn = key;
        plate.Draw(dc, this, chosen, chosen?.Background ?? Brushes.Transparent, travels);
        if (chosen is not null) chosen.GroundAway = Moving;
    }
}
