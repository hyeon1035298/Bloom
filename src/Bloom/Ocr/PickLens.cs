using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.Ocr;

/// The screen picker's lens with its card (ColorPick): the zoomed pixels in a rounded square with the frame round the
/// pixels sampled, and beside it the colour: its swatch, name and sample size, its HEX and RGB, and off-white and
/// off-black words on it with their contrast and grade; under them, in a pick of several, the colours collected so far.
/// The card sits right of the lens, or left of it (Flipped) when
/// the screen's edge leaves no room. Drawn dark on any theme, over the screen.
internal sealed class PickLens
{
    // the lens sits inset in the card by Inset on every side; the card's side is SideWidth wide
    private const double Inset = 9, LensRadius = 7, CardRadius = 12, SideWidth = 150;

    private static readonly SolidColorBrush Face = Frozen(Color.FromArgb(0xF0, 0x1E, 0x19, 0x1C)), Edge = Frozen(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF));
    private static readonly SolidColorBrush Rule = Frozen(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF)), Dim = Frozen(Color.FromRgb(0xBD, 0xBD, 0xC7));
    private static readonly SolidColorBrush ChipFill = Frozen(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF)), ChipInk = Frozen(Color.FromRgb(0xD4, 0xD4, 0xD8));
    private static readonly SolidColorBrush SwatchEdge = Frozen(Color.FromArgb(0x4D, 0xFF, 0xFF, 0xFF));

    public readonly SmoothBorder Root;
    private readonly Grid layout, lens;
    private readonly ImageBrush zoom;
    private readonly Rectangle zoomed, frameIn, frameOut;
    private readonly SmoothBorder lensBox, side;
    private readonly SolidColorBrush picked = new(); // the colour under the tip: one brush recoloured, not one made per move
    private readonly TextBlock name, area, hex, rgb, onWhite, onBlack, gradeWhite, gradeBlack, collectedSay;
    private readonly Border collectedBox;
    private readonly WrapPanel collectedRow;
    private double lensSide;

    /// A collected colour's swatch on the card: its side and the gap after it (eight fit the card's width in a row).
    private const double HeldSide = 12, HeldGap = 3;
    private bool flipped;

    /// The lens over `picture` (the frozen desktop, or a picture for QA).
    public PickLens(BitmapSource picture)
    {
        zoomed = ScreenGrab.Frozen(picture, new Int32Rect(0, 0, 1, 1));
        zoom = (ImageBrush)zoomed.Fill;
        lens = new Grid();
        lens.Children.Add(zoomed);
        // the frame round the sampled pixels: two rectangles, a light one inside a dark one
        frameIn = new Rectangle { Stroke = Palette.OffWhiteBrush, StrokeThickness = 1.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        frameOut = new Rectangle { Stroke = ColorInk.Dark, StrokeThickness = 1, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.7 };
        lens.Children.Add(frameIn);
        lens.Children.Add(frameOut);
        lensBox = new SmoothBorder { Margin = new Thickness(Inset), CornerRadius = new CornerRadius(LensRadius + 1), BorderBrush = Edge, BorderThickness = new Thickness(1), Padding = new Thickness(1), VerticalAlignment = VerticalAlignment.Center, Child = lens };

        // the side: swatch, name and the sample size; HEX and RGB; the two contrasts on the colour, their grades under them
        var top = new DockPanel { LastChildFill = true };
        var swatch = new SmoothBorder { Width = 20, Height = 20, CornerRadius = new CornerRadius(6), Background = picked, BorderBrush = SwatchEdge, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 8, 0) };
        DockPanel.SetDock(swatch, Dock.Left);
        top.Children.Add(swatch);
        area = Theme.T("", 11, ChipInk, Theme.Medium, false);
        var chip = new SmoothBorder { Background = ChipFill, CornerRadius = new CornerRadius(5), Padding = new Thickness(6, 1, 6, 2), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Child = area };
        DockPanel.SetDock(chip, Dock.Right);
        top.Children.Add(chip);
        name = Theme.T("", 12.5, Palette.OffWhiteBrush, Theme.Medium);
        name.VerticalAlignment = VerticalAlignment.Center;
        top.Children.Add(name);
        hex = Theme.T("", 16, Palette.OffWhiteBrush, Theme.Semi, false);
        hex.Margin = new Thickness(0, 7, 0, 0);
        rgb = Theme.T("", 11.5, Dim, Theme.Regular, false);
        Typography.SetNumeralAlignment(rgb, FontNumeralAlignment.Tabular);
        var tests = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        tests.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        tests.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
        tests.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        tests.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        tests.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        (onWhite, gradeWhite) = Test(tests, 0, ColorInk.Light);
        (onBlack, gradeBlack) = Test(tests, 2, ColorInk.Dark);
        // the colours collected (Shift+click) under a rule: how many, and their swatches in pick order
        collectedSay = Theme.T("", 10.5, Dim, Theme.Regular, false);
        collectedRow = new WrapPanel { Margin = new Thickness(0, 5, 0, 0) };
        var held = new StackPanel();
        held.Children.Add(collectedSay);
        held.Children.Add(collectedRow);
        collectedBox = new Border { BorderBrush = Rule, BorderThickness = new Thickness(0, 1, 0, 0), Margin = new Thickness(0, 9, 0, 0), Padding = new Thickness(0, 7, 0, 0), Visibility = Visibility.Collapsed, Child = held };
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(top);
        words.Children.Add(hex);
        words.Children.Add(rgb);
        words.Children.Add(tests);
        words.Children.Add(collectedBox);
        side = new SmoothBorder { Width = SideWidth, BorderBrush = Rule, Padding = new Thickness(13, 10, 12, 10), Child = words };

        layout = new Grid();
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        layout.Children.Add(lensBox);
        layout.Children.Add(side);
        Root = new SmoothBorder { Background = Face, BorderBrush = Edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(CardRadius), Child = layout, IsHitTestVisible = false };
        Place();
    }

    /// One of the two contrasts: "가" and its ratio in `ink` on a chip of the colour, the grade under it.
    private (TextBlock value, TextBlock grade) Test(Grid tests, int column, SolidColorBrush ink)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        line.Children.Add(Theme.T(Tr("가", "Aa"), 12, ink, Theme.Semi, false));
        var value = Theme.T("", 11.5, ink, Theme.Semi, false);
        value.Margin = new Thickness(5, 0, 0, 0);
        value.VerticalAlignment = VerticalAlignment.Center;
        Typography.SetNumeralAlignment(value, FontNumeralAlignment.Tabular);
        line.Children.Add(value);
        var chip = new SmoothBorder { Height = 22, CornerRadius = new CornerRadius(6), Background = picked, BorderBrush = SwatchEdge, BorderThickness = new Thickness(1), Child = line };
        Grid.SetColumn(chip, column);
        tests.Children.Add(chip);
        var grade = Theme.T("", 10.5, Dim, Theme.Regular, false);
        grade.HorizontalAlignment = HorizontalAlignment.Center;
        grade.Margin = new Thickness(0, 3, 0, 0);
        Grid.SetColumn(grade, column);
        Grid.SetRow(grade, 1);
        tests.Children.Add(grade);
        return (value, grade);
    }

    /// The lens `span` pixels across, each `mult` units wide, and the frame round `sample` × `sample` of them.
    public void View(int span, int mult, int sample)
    {
        lensSide = span * mult;
        zoomed.Width = lens.Width = lensSide;
        zoomed.Height = lens.Height = lensSide;
        lens.Clip = new RectangleGeometry(new Rect(0, 0, lensSide, lensSide), LensRadius, LensRadius);
        frameIn.Width = frameIn.Height = sample * mult + 2;
        frameOut.Width = frameOut.Height = sample * mult + 4;
        area.Text = $"{sample}×{sample}";
    }

    /// The pixels `viewbox` of the picture in the lens, and `c` (the colour picked there) on the card.
    public void Show(Rect viewbox, Color c)
    {
        zoom.Viewbox = viewbox;
        picked.Color = c;
        name.Text = ColorBook.Name(c);
        hex.Text = ColorBook.Hex(c);
        rgb.Text = ColorBook.Rgb(c);
        double white = ColorBook.Contrast(c, Colors.White), black = ColorBook.Contrast(c, Colors.Black);
        onWhite.Text = white.ToString("0.0", CultureInfo.InvariantCulture);
        onBlack.Text = black.ToString("0.0", CultureInfo.InvariantCulture);
        gradeWhite.Text = ContrastGrade.Label(white);
        gradeBlack.Text = ContrastGrade.Label(black);
    }

    /// The colours collected so far (none: the row is hidden).
    public void Collected(IReadOnlyList<Color> colors)
    {
        collectedBox.Visibility = colors.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        collectedSay.Text = Tr($"모은 색 {colors.Count}", $"Collected {colors.Count}");
        collectedRow.Children.Clear();
        foreach (var c in colors)
            collectedRow.Children.Add(new SmoothBorder { Width = HeldSide, Height = HeldSide, CornerRadius = new CornerRadius(3), Background = ColorInk.Frozen(c), BorderBrush = SwatchEdge, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, HeldGap, HeldGap) });
    }

    /// The card on the lens's left (true) or right.
    public bool Flipped
    {
        get => flipped;
        set
        {
            if (flipped == value) return;
            flipped = value;
            Place();
        }
    }

    /// How far the lens's middle is from the card's left edge with the card on the lens's left (`flipped`) or right.
    public double LensMiddle(bool flipped) => (flipped ? SideWidth : 0) + LensFrom + lensSide / 2;

    /// The card's edge, the inset and the lens box's edge and padding, before the pixels start.
    private const double LensFrom = 1 + Inset + 2;

    private void Place()
    {
        Grid.SetColumn(lensBox, flipped ? 1 : 0);
        Grid.SetColumn(side, flipped ? 0 : 1);
        side.BorderThickness = flipped ? new Thickness(0, 0, 1, 0) : new Thickness(1, 0, 0, 0);
    }

    private static SolidColorBrush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
