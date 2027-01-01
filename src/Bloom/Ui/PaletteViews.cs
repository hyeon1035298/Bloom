using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// 컬러 팔레트's own drawing: its header with − n +, its band of swatches and the row of 전체 복사's buttons in the
/// launcher, and the picture 전체 복사 puts on the clipboard.
internal static class PaletteViews
{
    // the band's height (the picked swatch's; the others are 2 × PaletteBand.Rise lower) and its margins
    private const double BandHeight = 148, CopyRowHeight = 44;

    /// The header line: 컬러 팔레트, then on the right `note` (how many colours, or 색 추출 중), the order shown
    /// (`orderName`; a click is `pickOrder` with the control, which offers the others under it) and, while its picture is
    /// there to make it again (`setCount`), − n + for how many colours.
    public static FrameworkElement Header(string note, string orderName, Action<FrameworkElement> pickOrder, int count, Action<int>? setCount)
    {
        var right = new StackPanel { Orientation = Orientation.Horizontal };
        var words = Theme.T(note, 11.5, Theme.P.TextFaint, null, false);
        words.VerticalAlignment = VerticalAlignment.Center;
        right.Children.Add(words);
        var order = OrderControl(orderName, pickOrder);
        order.Margin = new Thickness(OrderGap, 0, 0, 0);
        right.Children.Add(order);
        if (setCount is not null)
        {
            var label = Theme.T(Tr("색 개수", "Color Count"), 11.5, Theme.P.TextFaint, null, false);
            label.VerticalAlignment = VerticalAlignment.Center;
            label.Margin = new Thickness(14, 0, 8, 0);
            right.Children.Add(label);
            right.Children.Add(HomeViews.Stepper(count, PaletteExtract.MinCount, PaletteExtract.MaxCount, setCount,
                (Tr($"색 개수 ({PaletteExtract.MinCount}~{PaletteExtract.MaxCount}), − + 키", $"Color count ({PaletteExtract.MinCount}-{PaletteExtract.MaxCount}), − + keys"), Tr("한 색 줄이기", "Fewer colors"), Tr("한 색 늘리기", "More colors"))));
        }
        return Section2.Header(Tr("컬러 팔레트", "Color Palette"), null, extra: right);
    }

    /// The order control's room: its gap after the count (its own padding makes up the rest), its height.
    private const double OrderGap = 2, OrderHeight = 22;

    /// The order control's Tag (QA opens its choices where a click would).
    public const string OrderTag = "palette-order";

    /// The order shown as a quiet control in the header's words: its name and ▾ in the dim text colour, a hover fill,
    /// and no fill or edge otherwise, so it reads as part of the line.
    private static SmoothBorder OrderControl(string name, Action<FrameworkElement> pick)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(Theme.Label(name, 11.5, Theme.P.TextDim, Theme.Medium, inBorder: true));
        var chevron = Theme.Glyph(G.ChevronDown, 8, Theme.P.TextFaint);
        chevron.VerticalAlignment = VerticalAlignment.Center;
        chevron.Margin = new Thickness(6, 1, 0, 0);
        line.Children.Add(chevron);
        var b = new SmoothBorder { Height = OrderHeight, CornerRadius = Radii.Control(OrderHeight), Padding = new Thickness(6, 0, 7, 0), Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = line, ToolTip = Tr("색 순서 바꾸기", "Change color order"), VerticalAlignment = VerticalAlignment.Center, Tag = OrderTag };
        b.MouseEnter += (_, _) => b.Background = Theme.P.Hover;
        b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
        b.MouseLeftButtonDown += (_, e) => e.Handled = true; // the search line keeps the focus
        b.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            pick(b);
        };
        return b;
    }

    /// The band as the list's row for the colour picked (`item`: Enter copies its HEX): the swatches edge to edge, each
    /// as wide as its share (PaletteBand), the picked one ringed in the text colour with its name, HEX large, RGB and share,
    /// and ↵ on it while the row is chosen. A click on a swatch is `pick`. `busy`: being made again, so they are faded.
    /// `shares`: the shares are written on the swatches (not for colours collected in a screen pick, all equal).
    public static Row BandRow(ResultItem item, IReadOnlyList<PaletteColor> colors, int selected, bool busy, bool shares, Action<int> pick)
    {
        var widths = new double[colors.Count];
        for (int i = 0; i < colors.Count; i++) widths[i] = colors[i].Share;
        var band = new PaletteBand(widths, selected) { Opacity = busy ? 0.45 : 1 };
        var fits = new Action<double>[colors.Count];
        FrameworkElement? enter = null;
        for (int i = 0; i < colors.Count; i++)
        {
            bool first = i == 0, last = i == colors.Count - 1;
            var (swatch, fit, cap) = i == selected ? Picked(colors[i], shares) : Swatch(colors[i], first, last, shares);
            fits[i] = fit;
            enter ??= cap;
            int at = i;
            swatch.MouseLeftButtonDown += (_, e) => e.Handled = true; // the search line keeps the focus
            swatch.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true; // the swatch's own click, not the row's (which would copy the picked one)
                pick(at);
            };
            band.Children.Add(swatch);
        }
        band.Fitted = (i, width) => fits[i](width);
        var r = new Row(item, BandHeight) { Margin = new Thickness(LauncherSpace.Side, 0, LauncherSpace.Side, 4), Padding = new Thickness(0), CornerRadius = new CornerRadius(0), Child = band };
        r.OwnLook = chosen =>
        {
            if (enter is not null) enter.Visibility = chosen ? Visibility.Visible : Visibility.Collapsed;
        };
        r.OwnLook(false);
        return r;
    }

    /// A swatch not picked: its share at the top, its HEX at the bottom with its RGB under it where there is room.
    private static (FrameworkElement swatch, Action<double> fit, FrameworkElement? cap) Swatch(PaletteColor p, bool first, bool last, bool shares)
    {
        var c = p.Color;
        var ink = ColorInk.On(c);
        var g = new Grid();
        var share = Theme.T(Percent(p.Share), 12, ink, Theme.Medium, false);
        share.Visibility = shares ? Visibility.Visible : Visibility.Collapsed;
        share.Opacity = 0.85;
        share.Margin = new Thickness(12, 10, 8, 0);
        share.VerticalAlignment = VerticalAlignment.Top;
        g.Children.Add(share);
        var foot = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(12, 0, 6, 10) };
        var hex = Theme.T(ColorBook.Hex(c), TextSize.Aside, ink, Theme.Medium, false);
        foot.Children.Add(hex);
        var rgb = Theme.T($"{c.R}, {c.G}, {c.B}", 11, ink, Theme.Regular, false);
        rgb.Opacity = 0.8;
        Typography.SetNumeralAlignment(rgb, FontNumeralAlignment.Tabular);
        foot.Children.Add(rgb);
        g.Children.Add(foot);
        var block = new SmoothBorder
        {
            CornerRadius = new CornerRadius(first ? Radii.Raised.TopLeft : 0, last ? Radii.Raised.TopRight : 0,
                last ? Radii.Raised.BottomRight : 0, first ? Radii.Raised.BottomLeft : 0),
            Background = ColorInk.Frozen(c),
            ClipToBounds = true,
            Cursor = Cursors.Hand,
            ToolTip = $"{ColorBook.Hex(c)}, {ColorBook.Rgb(c)}, {ColorBook.Name(c)}",
            Child = g,
        };
        void Fit(double width)
        {
            bool roomy = width >= RoomyFrom;
            rgb.Visibility = width >= RgbFrom ? Visibility.Visible : Visibility.Collapsed;
            hex.FontSize = roomy ? TextSize.Aside : 10.5;
            share.Margin = new Thickness(roomy ? 12 : 7, 10, 4, 0);
            foot.Margin = new Thickness(roomy ? 12 : 7, 0, 2, 10);
        }
        return (block, Fit, null);
    }

    /// A swatch narrower than this shows its HEX alone (its RGB shows once it is picked).
    private const double RgbFrom = 150;

    /// Under these widths the picked swatch drops its RGB, then draws its HEX smaller (ten colours at 760).
    private const double PickedRgbFrom = 230, PickedLargeFrom = 170;

    /// Under this width a swatch not picked draws its words smaller and nearer its edge, so "#F6EFE4" fits PaletteBand.Floor.
    private const double RoomyFrom = 84;

    /// The picked swatch's ↵: its ink at about 15% under it, about 25% round it.
    private const byte CapFill = 0x26, CapEdge = 0x40;

    /// The picked swatch: ringed in the text colour (a gap of the window's colour inside the ring), its share and ↵ at the top, its
    /// name and HEX large at the lower left, its RGB at the lower right.
    private static (FrameworkElement swatch, Action<double> fit, FrameworkElement? cap) Picked(PaletteColor p, bool shares)
    {
        var c = p.Color;
        var ink = ColorInk.On(c);
        var g = new Grid();
        var share = Theme.T(Percent(p.Share), 13, ink, Theme.Medium, false);
        share.Visibility = shares ? Visibility.Visible : Visibility.Collapsed;
        share.Margin = new Thickness(16, 13, 8, 0);
        share.VerticalAlignment = VerticalAlignment.Top;
        g.Children.Add(share);
        var cap = EnterOn(ink);
        cap.Margin = new Thickness(0, 10, 10, 0);
        g.Children.Add(cap);
        var id = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(16, 0, 8, 12) };
        id.Children.Add(Theme.T(ColorBook.Name(c), 13, ink, Theme.Medium, false));
        var hex = Theme.T(ColorBook.Hex(c), 30, ink, Theme.Semi, false);
        id.Children.Add(hex);
        g.Children.Add(id);
        var rgb = Theme.T(ColorBook.Rgb(c), TextSize.Aside, ink, Theme.Regular, false);
        rgb.HorizontalAlignment = HorizontalAlignment.Right;
        rgb.VerticalAlignment = VerticalAlignment.Bottom;
        rgb.Margin = new Thickness(0, 0, 16, 19);
        Typography.SetNumeralAlignment(rgb, FontNumeralAlignment.Tabular);
        g.Children.Add(rgb);
        var block = new SmoothBorder { CornerRadius = Radii.Grown(Radii.Raised, -4), Background = ColorInk.Frozen(c), ClipToBounds = true, Child = g, Cursor = Cursors.Hand, ToolTip = $"{ColorBook.Hex(c)}, {ColorBook.Rgb(c)}, {ColorBook.Name(c)}" };
        var gap = new SmoothBorder { CornerRadius = Radii.Grown(Radii.Raised, -2), BorderThickness = new Thickness(2), BorderBrush = Theme.P.Solid, Child = block };
        var ring = new SmoothBorder { CornerRadius = Radii.Raised, BorderThickness = new Thickness(2), BorderBrush = Theme.P.Text, Child = gap };
        void Fit(double width)
        {
            rgb.Visibility = width >= PickedRgbFrom ? Visibility.Visible : Visibility.Collapsed;
            hex.FontSize = width >= PickedLargeFrom ? 30 : 20;
        }
        return (ring, Fit, cap);
    }

    /// ↵ as a key cap in a colour's own `ink` (the theme's cap would vanish on a colour), for its upper right corner.
    private static SmoothBorder EnterOn(SolidColorBrush ink)
    {
        var enter = Theme.T("↵", 12, ink, Theme.Medium, false);
        enter.HorizontalAlignment = HorizontalAlignment.Center;
        enter.VerticalAlignment = VerticalAlignment.Center;
        return new SmoothBorder { MinWidth = 22, Height = 20, CornerRadius = Radii.Key, Background = ColorInk.Faded(ink, CapFill), BorderBrush = ColorInk.Faded(ink, CapEdge), BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Child = enter };
    }

    /// 전체 복사's row: on the right 전체 복사 and a button for each of its choices for the
    /// mouse. As a row (`item`) its Enter opens the same choices as a list, as before.
    public static Row CopyRow(ResultItem item, IReadOnlyList<ActionItem> choices)
    {
        var r = new Row(item, CopyRowHeight) { CornerRadius = Radii.Row };
        r.Add(new FrameworkElement(), new GridLength(1, GridUnitType.Star));
        var label = Theme.T(Tr("전체 복사", "Copy all"), 12, Theme.P.TextFaint, null, false);
        label.VerticalAlignment = VerticalAlignment.Center;
        label.Margin = new Thickness(8, 0, 6, 0);
        r.Add(label, GridLength.Auto);
        foreach (var b in CopyButtons(choices)) r.Add(b, GridLength.Auto);
        r.KeepEnter();
        return r;
    }

    private static IEnumerable<SmoothBorder> CopyButtons(IReadOnlyList<ActionItem> choices)
    {
        var words = new[] { Tr("HEX 목록", "HEX list"), Tr("CSS 변수", "CSS variables"), Tr("팔레트 이미지(PNG)", "Palette image (PNG)") };
        for (int i = 0; i < choices.Count && i < words.Length; i++)
        {
            var b = CopyButton(choices[i].Glyph, words[i], choices[i].Title, choices[i].Run);
            b.Margin = new Thickness(6, 0, 0, 0);
            yield return b;
        }
    }

    /// One of 전체 복사's choices as a small button: its glyph and short name, the full name as its tip.
    private static SmoothBorder CopyButton(char glyph, string text, string tip, Action run)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        var g = Theme.Glyph(glyph, 11, Theme.P.TextDim);
        g.VerticalAlignment = VerticalAlignment.Center;
        g.Margin = new Thickness(0, 1, 6, 0);
        line.Children.Add(g);
        line.Children.Add(Theme.Label(text, 12, Theme.P.Text, Theme.Medium, inBorder: true));
        var b = ButtonLook.Apply(new SmoothBorder { Role = () => Radii.Control(28), Height = 28, Padding = new Thickness(9, 0, 10, 0), Cursor = Cursors.Hand, Child = line, ToolTip = tip, VerticalAlignment = VerticalAlignment.Center });
        b.MouseLeftButtonDown += (_, e) => e.Handled = true; // the search line keeps the focus
        b.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true; // the button's own click, not the row's (which opens the choices)
            run();
        };
        return b;
    }

    /// "34%", "<1%".
    public static string Percent(double share) => share < 0.01 ? "<1%" : Math.Round(share * 100).ToString(CultureInfo.InvariantCulture) + "%";

    /// 전체 복사 › 팔레트 이미지: the swatches side by side on white, each with its HEX under it.
    public static BitmapSource Picture(IReadOnlyList<Color> colors)
    {
        const int Side = 160, Label = 44;
        int width = Math.Max(1, colors.Count) * Side, height = Side + Label;
        var face = new Typeface(Theme.Sans, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(Palette.OffWhiteBrush, null, new Rect(0, 0, width, height));
            for (int i = 0; i < colors.Count; i++)
            {
                dc.DrawRectangle(ColorInk.Frozen(colors[i]), null, new Rect(i * Side, 0, Side, Side));
                var text = new FormattedText(ColorBook.Hex(colors[i]), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, 17, ColorInk.Dark, 1.0);
                dc.DrawText(text, new Point(i * Side + (Side - text.Width) / 2, Side + (Label - text.Height) / 2));
            }
        }
        var picture = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        picture.Render(dv);
        picture.Freeze();
        return picture;
    }
}
