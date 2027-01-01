using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Bloom.Ui;

/// One of the taskbar's small icons on 작업표시줄 꾸미기's card: its glyph and its name in a capsule. As wide on as off: it
/// keeps the room its semibold name takes, so none beside it moves.
internal sealed class TaskbarEditChip : TaskbarPieceButton
{
    private const double High = ActionButton.SmallHeight, NameSize = TextSize.Note, GlyphSize = 14, GlyphGap = 7, Side = 13;

    private readonly TextBlock? icon;

    /// `glyph`: '\0' for none (더보기).
    public TaskbarEditChip(char glyph, string label, Action press) : base(label, NameSize, press)
    {
        Height = High;
        Role = () => Radii.Control(High);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        if (glyph != '\0')
        {
            icon = Theme.Glyph(glyph, GlyphSize, Theme.P.TextDim);
            icon.Width = GlyphSize;
            icon.Margin = new Thickness(0, 0, GlyphGap, 0);
            row.Children.Add(icon);
        }
        row.Children.Add(Words);
        Child = row;
        Say(label);
        Ready();
    }

    /// Gives it that name, and the width it takes.
    public void Say(string label)
    {
        Words.Text = label;
        AutomationProperties.SetName(this, label);
        double words = Math.Ceiling(TextWidth.Of(label, NameSize, Theme.Semi));
        Words.MinWidth = words;
        Width = 2 * Side + words + (icon is null ? 0 : GlyphSize + GlyphGap);
    }

    protected override void Paint()
    {
        base.Paint();
        if (icon is not null) icon.Foreground = Words.Foreground;
    }
}
