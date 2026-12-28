using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shell;

namespace Bloom.Ui;

/// The look tool windows (ToolWindow) and document windows (DocWindow) share: Bloom's glass, a 40-dip head that is the
/// window's caption (the handle to drag it by) with the window's name and buttons, a hairline under it or a card
/// (ContentCard), the content below; the window sized by its edges.
internal static class GlassFrame
{
    public const double HeadHeight = 40;

    /// The head's name in from the window's left edge, and its buttons in from the right.
    public const double NameInset = 14, ButtonsInset = 6;

    /// From the card the content lies on to the window's edge, as far as its corner is inside the window's.
    public const double CardEdge = 12;

    /// The window's buttons on a ground of a tool's own.
    public const double WholeButtonSize = 30;

    /// The window made ready for the glass: transparent, drawn sharp, its caption the head. `moves`: it is dragged by that
    /// and sized by its edges.
    public static void Prepare(Window w, bool moves = true)
    {
        w.WindowStyle = WindowStyle.SingleBorderWindow;
        w.Background = Brushes.Transparent;
        w.UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(w, TextFormattingMode.Display);
        WindowChrome.SetWindowChrome(w, new WindowChrome { CaptionHeight = moves ? HeadHeight : 0, GlassFrameThickness = new Thickness(-1), ResizeBorderThickness = new Thickness(moves ? 6 : 0), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
    }

    /// The caption on the left, `buttons` on the right.
    public static Grid Head(char glyph, string title, StackPanel buttons, out FrameworkElement name)
    {
        var head = new Grid { Margin = new Thickness(NameInset, 0, ButtonsInset, 0) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        name = Name(glyph, title);
        head.Children.Add(name);
        buttons.Orientation = Orientation.Horizontal;
        buttons.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(buttons, 1);
        head.Children.Add(buttons);
        return head;
    }

    /// The glyph belongs to the taskbar; in the caption only the name is needed.
    public static TextBlock Name(char glyph, string title) => Theme.T(title, 14, Theme.P.Text, Theme.Semi);

    /// The window's whole surface: the head, its line, the content; drawn at Bloom's scale by the caller.
    public static SmoothBorder Frame(FrameworkElement head, FrameworkElement content)
    {
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(HeadHeight) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(head);
        var line = new PartLine();
        Grid.SetRow(line, 1);
        grid.Children.Add(line);
        var card = new ContentCard(new Thickness(CardEdge, 0, CardEdge, CardEdge)) { Child = content };
        Grid.SetRow(card, 2);
        grid.Children.Add(card);
        return new SmoothBorder { Child = grid };
    }

    /// A glyph button that still takes clicks inside the draggable head.
    public static SmoothBorder HeadButton(char glyph, string tip, Action click)
    {
        var b = ToolUi.Button(new InvokeBorder(click), glyph, tip, click);
        b.Margin = new Thickness(4, 0, 0, 0);
        WindowChrome.SetIsHitTestVisibleInChrome(b, true);
        return b;
    }

    /// The same on the ground of a tool that draws its whole window (IWholeTool).
    public static SmoothBorder WholeButton(char glyph, string tip, Action click, Palette look)
    {
        var b = new GlyphKey(glyph, tip, click, look, 12, seated: true) { Width = WholeButtonSize, Height = WholeButtonSize, Margin = new Thickness(6, 0, 0, 0) };
        WindowChrome.SetIsHitTestVisibleInChrome(b, true);
        return b;
    }

    /// Such a window's glass: only its edge and shadow, as the tool's own ground covers the rest.
    public static void PaintWhole(Window w, Palette look)
    {
        IntPtr hwnd = new System.Windows.Interop.WindowInteropHelper(w).Handle;
        if (hwnd != IntPtr.Zero) WindowGlass.Apply(w, true, false, (x, y, zoomed) => WindowGlass.Whole(hwnd, x, y, zoomed, Radii.Small), look.Solid.Color);
    }

    /// The theme now: the window is one glass piece with the corners the style gives a small one (WindowGlass); the glass's own
    /// window draws it (the frame stays clear), or the frame draws it in the solid colour.
    public static void Paint(Window w, SmoothBorder frame)
    {
        IntPtr hwnd = new System.Windows.Interop.WindowInteropHelper(w).Handle;
        var fill = hwnd != IntPtr.Zero ? WindowGlass.Apply(w, Theme.P.Dark, Theme.Acrylic, (x, y, zoomed) => WindowGlass.Whole(hwnd, x, y, zoomed, Radii.Small)) : SheetFill.Solid;
        SheetPaint.Piece(frame, fill, Radii.Small);
    }
}
