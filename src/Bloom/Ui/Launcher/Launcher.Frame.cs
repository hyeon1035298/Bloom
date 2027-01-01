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
    private const double ResizeEdge = 6;

    // the search line's parts and the footer's
    private readonly Grid bar = new(), foot = new();
    private readonly StackPanel corner = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

    // A separate measure boundary for the auto column, with no surface behind the icons.
    private readonly Decorator cornerPiece = new() { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private static double WideBarSide => LauncherSpace.Side - PageInset;
    private bool FoldedRail => workspaceKey?.Can == true && railColumn.Width.Value == 0;
    private double BackCenter => FoldedRail ? 60 - PageInset : 25;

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
        FitWorkspace(force: true);
    }

    private void LaySearchLine()
    {
        bool wide = workspaceKey?.Can == true;
        bool back = wide && workspaceKey?.Back == true;
        lead.Visibility = wide && !back ? Visibility.Collapsed : Visibility.Visible;
        lead.Margin = new Thickness(0, 0, back ? 8 : LeadGap, 0);
        // Without the rail, leave room for the fixed button. With it, start at the card's text.
        double left = LauncherSpace.Side;
        if (wide) left = back ? BackCenter - LeadWidth / 2 : FoldedRail ? WideBarSide + BarButtonSize : HomePlate.FrameSide + HomePlate.Pad;
        double right = wide ? WideBarSide : LauncherSpace.Side;
        if (!wide || !EditShelf) right -= (BarButtonSize - BarGlyph) / 2;
        bar.Margin = new Thickness(left, 0, right, 0);
    }

    private void LayBands()
    {
        LaySearchLine();
        lineBox.FontSize = lineHint.FontSize = BoxText;
        chip.Height = ModeChipHeight;
        chip.Padding = new Thickness(ModeChipPad, 0, ModeChipPad, 0);
        chip.Margin = new Thickness(0, 0, LeadGap, 0);
        chip.Restyle();
        chipText.FontSize = ModeChipText;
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

    // The resize strip is in screen DIPs; the content, including its scrollbar, follows Bloom's zoom.
    private static double BodyBarRight => UiStyle.Liquid ? Theme.ScrollMargin.Right : Math.Max(Theme.ScrollMargin.Right, ResizeEdge / Theme.Scale);

    private void FitBodyBars()
    {
        var room = ContentCard.BarRoom(BodyBarRight);
        scroll.Resources[BodyBarRoom] = room;
        if (insightsPage is not null) insightsPage.Resources[BodyBarRoom] = room;
    }

    /// The list and the preview beside it, parted by a line.
    private void LayBody()
    {
        contentCard.Restyle();
        FitBodyBars();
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
        var fill = real ? WindowGlass.Apply(this, Theme.P.Dark, Theme.Acrylic, Sheet) : SheetPaint.Alone;
        SheetPaint.Piece(frame, fill, Radii.Window);
        workspaceGlass = fill == SheetFill.None;
        // A native rim is drawn outside WPF, but takes the same space as the fallback rim.
        if (workspaceGlass) frame.BorderThickness = new Thickness(1);
        PaintWorkspace();
    }

    private SheetShape Sheet(int w, int h, bool zoomed) => WindowGlass.Whole(Handle, w, h, zoomed, Radii.Window);
}
