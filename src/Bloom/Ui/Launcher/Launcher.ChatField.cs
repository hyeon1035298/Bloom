using System.Windows;
using System.Windows.Controls;
using Bloom.App;

namespace Bloom.Ui;

/// The room in the quick AI's field: what is typed keeps the least a line needs, and what stands beside it gives way one
/// thing after another, each of them in 더보기 or on a tooltip too.
internal sealed partial class Launcher
{
    /// The least room for the words typed, about eight of Hangul.
    private const double FieldLeast = 150;

    /// The most of a folder's, a model's or an attached page's name once there is little room, and once there is less.
    private const double ShortName = 88, LeastName = 56;

    /// What a field with too little room does without, each with all before it.
    private enum FieldStep
    {
        Nothing,
        LongNames,
        Attach,
        EndSession,
        Level,
        Pin,
        ShortNames,
        LongAttached,
        Names,
    }

    private FieldStep without;

    /// What `without` was last worked out for: how wide the field is, the first of its chips (made anew with whatever they
    /// say), what is attached, and which buttons there are.
    private (double Wide, UIElement? Chip, string Attached, bool Pinned, Visibility Window) fitted;

    /// Asked with every key typed: the parts are measured only when one of them, or the field, is another one. In every
    /// other view they are as they were.
    private void FitField()
    {
        if (Mode != Mode.Chat || InComposer)
        {
            UnfitField();
            return;
        }
        var now = (bar.ActualWidth, hint.Children.Count > 0 ? hint.Children[0] : null, chip.Visibility == Visibility.Visible ? chipText.Text : "", Pinned, windowButton.Visibility);
        if (now == fitted || bar.ActualWidth <= 0)
        {
            HideButtons();
            return;
        }
        fitted = now;
        for (without = FieldStep.Nothing; ; without++)
        {
            LayField();
            if (without == FieldStep.Names || RoomToType() >= FieldLeast) return;
        }
    }

    private void LayField()
    {
        attachButton.Visibility = Visibility.Visible;
        pinButton.Visibility = Pinned ? Visibility.Visible : Visibility.Collapsed;
        HideButtons();
        double name = without switch
        {
            FieldStep.Nothing => double.PositiveInfinity,
            < FieldStep.ShortNames => ShortName,
            < FieldStep.Names => LeastName,
            _ => 0,
        };
        foreach (UIElement part in hint.Children) PickChip.Shorten(part, name, level: without < FieldStep.Level);
        // 세션 종료 is the last chip, after another
        if (hint.Children is [_, .., { } last] && last is not PickChip) last.Visibility = without < FieldStep.EndSession ? Visibility.Visible : Visibility.Collapsed;
        hint.InvalidateMeasure();
        bool cut = without >= FieldStep.LongAttached;
        chipText.TextTrimming = cut ? TextTrimming.CharacterEllipsis : TextTrimming.None;
        chipText.MaxWidth = cut ? ShortName : double.PositiveInfinity;
        chip.ToolTip = cut ? chipText.Text : null;
        chip.InvalidateMeasure();
    }

    private void HideButtons()
    {
        if (without >= FieldStep.Attach) attachButton.Visibility = Visibility.Collapsed;
        if (without >= FieldStep.Pin) pinButton.Visibility = Visibility.Collapsed;
    }

    /// What the parts beside the words leave of the field.
    private double RoomToType()
    {
        var free = new Size(double.PositiveInfinity, double.PositiveInfinity);
        double room = bar.ActualWidth;
        cornerPiece.InvalidateMeasure(); // a button in it that came or went told only the row they stand in
        foreach (UIElement part in bar.Children)
        {
            if (Grid.GetColumn(part) == TypedColumn) continue;
            part.Measure(free);
            room -= part.DesiredSize.Width;
        }
        return room;
    }

    /// The column of the search line the words typed are in.
    private const int TypedColumn = 2;

    /// The parts as every other view and style has them.
    private void UnfitField()
    {
        if (fitted == default) return;
        fitted = default;
        without = FieldStep.Nothing;
        chipText.TextTrimming = TextTrimming.None;
        chipText.MaxWidth = double.PositiveInfinity;
        chip.ToolTip = null;
    }
}
