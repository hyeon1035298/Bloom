using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shell;

namespace Bloom.Ui;

/// The look tool windows (ToolWindow) and document windows (DocWindow) share: Bloom's glass, a 40-dip head that is the
/// window's caption (the handle to drag it by) with the window's glyph, name and buttons, a hairline under it, the
/// content below; the window sized by its edges.
internal static class GlassFrame
{
    public const double HeadHeight = 40;

    /// The head's name in from the window's left edge, and its buttons in from the right.
    public const double NameInset = 14, ButtonsInset = 6;

    /// The window made ready for the glass: transparent, drawn sharp, its caption the head.
    public static void Prepare(Window w)
    {
        w.WindowStyle = WindowStyle.SingleBorderWindow;
        w.Background = Brushes.Transparent;
        w.UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(w, TextFormattingMode.Display);
        WindowChrome.SetWindowChrome(w, new WindowChrome { CaptionHeight = HeadHeight, GlassFrameThickness = new Thickness(-1), ResizeBorderThickness = new Thickness(6), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
    }

    /// The head: the glyph and the name on the left (`name`, for its tooltip), `buttons` on the right.
    public static Grid Head(char glyph, string title, StackPanel buttons, out FrameworkElement name)
    {
        var head = new Grid { Margin = new Thickness(NameInset, 0, ButtonsInset, 0) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var stack = Name(glyph, title);
        head.Children.Add(stack);
        buttons.Orientation = Orientation.Horizontal;
        buttons.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(buttons, 1);
        head.Children.Add(buttons);
        name = stack;
        return head;
    }

    /// The window's glyph and name as a head shows them (its first child the glyph).
    public static StackPanel Name(char glyph, string title)
    {
        var stack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var mark = Theme.Glyph(glyph, 13, Theme.P.Accent);
        mark.Margin = new Thickness(0, 0, 8, 0);
        stack.Children.Add(mark);
        stack.Children.Add(Theme.T(title, 13, Theme.P.Text, Theme.Semi));
        return stack;
    }

    /// The window's whole surface: the head, its line, the content; drawn at Bloom's scale by the caller.
    public static SmoothBorder Frame(FrameworkElement head, FrameworkElement content)
    {
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(HeadHeight) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(head);
        var line = new SmoothBorder { Background = Theme.P.Line };
        Grid.SetRow(line, 1);
        grid.Children.Add(line);
        Grid.SetRow(content, 2);
        grid.Children.Add(content);
        return new SmoothBorder { Child = grid };
    }

    /// A glyph button that still takes clicks inside the draggable head.
    public static SmoothBorder HeadButton(char glyph, string tip, Action click)
    {
        var b = ToolUi.Button(new InvokeBorder(click), glyph, tip, click);
        b.Margin = new Thickness(2, 0, 0, 0);
        WindowChrome.SetIsHitTestVisibleInChrome(b, true);
        return b;
    }

    /// The theme now: the window is one glass piece at the style's window radius (DewGlass); the glass's own window
    /// draws it (the frame stays clear), or the frame draws it in the solid colour.
    public static void Paint(Window w, SmoothBorder frame)
    {
        IntPtr hwnd = new System.Windows.Interop.WindowInteropHelper(w).Handle;
        var fill = hwnd != IntPtr.Zero ? DewGlass.Apply(w, Theme.P.Dark, Theme.Acrylic, (x, y, zoomed) => DewGlass.Whole(hwnd, x, y, zoomed)) : DewFill.Solid;
        DewPaint.Piece(frame, fill, Radii.GlassWindow);
    }
}
