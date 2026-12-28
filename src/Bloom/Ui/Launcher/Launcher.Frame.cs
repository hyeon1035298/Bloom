using System;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// The launcher's frame: one sheet with the search line as a band at its top and the footer one at its bottom, each parted
/// from the list as the style has it (PartLine, EdgeFade); the working line's sweep runs along the upper edge. The window
/// keeps its size, and the style switches back and forth while it is open (ApplyTheme lays it out again).
internal sealed partial class Launcher
{
    /// The rule under the search line and over the footer (dip), a part of their heights.
    private const double RuleHeight = PartLine.Thick, BarHeight = LauncherSpace.Bar - RuleHeight, FootHeight = LauncherSpace.Foot - RuleHeight;

    // the search line's parts and the footer's
    private readonly Grid bar = new(), foot = new();
    private readonly StackPanel corner = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

    /// What the buttons at the search line's end lie on, in a style that has it (FramePiece): from it to what is before it, how
    /// far it goes past them, and how high it is.
    private const double CornerGap = 8, CornerPast = 6, CornerHigh = 38;
    private readonly SmoothBorder cornerPiece = new() { VerticalAlignment = VerticalAlignment.Center, Role = () => Radii.Control(CornerHigh), Look = DressCorner };

    private static void DressCorner(SmoothBorder piece)
    {
        bool seen = FramePiece.Dress(piece);
        double side = CornerPast - piece.BorderThickness.Left; // the line inside its edge takes room too
        piece.Padding = new Thickness(side, 0, side, 0);
        // Its middle would lie half a DIP over the line's and round up: a DIP over it keeps the buttons where they are without it.
        piece.Height = seen ? CornerHigh : double.NaN;
        piece.Margin = seen ? new Thickness(CornerGap, 1, -CornerPast, 0) : new Thickness(CornerGap - CornerPast, 0, -CornerPast, 0);
    }

    // what lies between the search line, the list and the footer; the working line's sweep goes over the upper one
    private readonly Grid searchLine = new(), footLine = new();
    private readonly PartLine searchRule = new(), footRule = new();

    /// Bloom's mark at the footer's start.
    private readonly Image footMark = FlowerImage(16);

    private string laid = ""; // the style the frame is laid out for (UiStyle.Key)

    /// The rows and the parts laid out for the style in use.
    private void LayFrame()
    {
        laid = UiStyle.Key;
        var rows = layout.RowDefinitions;
        rows[0].Height = new GridLength(BarHeight);
        rows[1].Height = rows[3].Height = new GridLength(RuleHeight);
        rows[4].Height = new GridLength(FootHeight);
        LayBands();
        LayBody();
    }

    private void LayBands()
    {
        // the last button ends on the side line with its icon, not its press area
        bar.Margin = new Thickness(LauncherSpace.Side, 0, LauncherSpace.Side - (BarButtonSize - BarGlyph) / 2, 0);
        box.FontSize = placeholder.FontSize = BoxText;
        chip.Height = ModeChipHeight;
        chip.Padding = new Thickness(ModeChipPad, 0, ModeChipPad, 0);
        chip.Margin = new Thickness(0, 0, LeadGap, 0);
        chip.Restyle();
        chipText.FontSize = ModeChipText;
        cornerPiece.Restyle();
        foreach (SmoothBorder b in corner.Children)
        {
            b.Width = b.Height = BarButtonSize;
            b.Margin = new Thickness(0, 0, 0, 0);
            b.Restyle(); // a switch made before the launcher was first shown never reached it (Restyles walks shown windows)
        }
        searchRule.Restyle();
        footRule.Restyle();
        foot.Margin = new Thickness(LauncherSpace.Side, 0, LauncherSpace.Side, 0);
        footContext.Margin = new Thickness(10, 0, LauncherSpace.HintGap, 0);
    }

    /// The list and the preview beside it, parted by a line.
    private void LayBody()
    {
        contentCard.Restyle();
        listFade.Refresh();
        previewFrame.Background = null;
        previewFrame.BorderBrush = Theme.P.Line;
        previewFrame.BorderThickness = new Thickness(1, 0, 0, 0);
        previewFrame.CornerRadius = default;
        previewFrame.Margin = default;
        month.BorderThickness = new Thickness(0, 0, 1, 0);
        preview.LayOut();
        resultPane?.LayOut();
    }

    /// The theme: the glass's own window draws the sheet; the launcher paints it itself when it can't (no glass could be
    /// made) or when only WPF draws it (QA pictures).
    private void PaintGlass()
    {
        bool real = !Capturing && Handle != IntPtr.Zero;
        var fill = real ? WindowGlass.Apply(this, Theme.P.Dark, Theme.Acrylic, Sheet) : SheetFill.Solid;
        SheetPaint.Piece(frame, fill, Radii.Window);
    }

    private SheetShape Sheet(int w, int h, bool zoomed) => WindowGlass.Whole(Handle, w, h, zoomed, Radii.Window);
}
