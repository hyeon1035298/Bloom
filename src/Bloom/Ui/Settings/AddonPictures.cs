using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Addons;

namespace Bloom.Ui;

/// The pictures of the add-on pages (설정 > 애드온): the mark at the head of an add-on's page (Seat), an option's
/// (PictureChoice) and a switch's thumb on its row's left, as the add-on's schema ships them (AddonPicture, drawn by Pic);
/// null where it has none. And those of Bloom's own usage settings (아이콘 색, 이름표, 홈 사용량 모양).
internal static class AddonPictures
{
    private static Color Claude => Theme.P.Claude.Color;
    private static Color Gpt => Theme.P.ChatGpt.Color;

    public const double SeatSize = 44;

    /// An add-on's mark on its seat: what it does, drawn small, faint while it is off; `glyph` where Bloom has no drawing of it.
    public static SmoothBorder Seat(string id, char glyph, bool on)
    {
        FrameworkElement mark = Mark(id, new Pic(on, 28, 28))?.Done() ?? Theme.Glyph(glyph, 20, on ? Theme.P.TileFg : Theme.P.TextFaint);
        mark.HorizontalAlignment = HorizontalAlignment.Center;
        mark.VerticalAlignment = VerticalAlignment.Center;
        return new SmoothBorder { Width = SeatSize, Height = SeatSize, CornerRadius = Radii.App(SeatSize), Background = Theme.P.Tile, Child = mark };
    }

    private static Pic? Mark(string id, Pic p) => id switch
    {
        // a pill with what is on it
        AddonProtocol.Id => p.Outline(1, 8, 26, 12, 6, 1.5, 1).Dot(8.5, 14, 1.9, accent: true).Dot(14, 14, 1.9).Dot(19.5, 14, 1.9),
        // two monitors, each with a window of its own
        "alt-tab-per-monitor" => p.Outline(1, 7, 12, 10, 2.5, 1.5, 1).Acc(4, 10, 6, 4, 1).Box(4.5, 19, 5, 1.5, 0.75, 1)
            .Outline(15, 7, 12, 10, 2.5, 1.5, 1).Box(18, 10, 6, 4, 1, 0.45).Box(18.5, 19, 5, 1.5, 0.75, 1),
        // a monitor filled up to its brightness
        "brightness" => p.Outline(2, 4, 24, 16, 3.5, 1.5, 1).Acc(5, 7, 11, 10, 1.5).Box(9, 22.5, 10, 1.5, 0.75, 1),
        // a memory module filled up to its use
        "memory-clean" => p.Outline(1, 7, 26, 11, 2.5, 1.5, 1).Acc(4, 10, 10, 5, 1).Box(5, 20, 1.5, 3, 0.5, 1).Box(10.5, 20, 1.5, 3, 0.5, 1)
            .Box(16, 20, 1.5, 3, 0.5, 1).Box(21.5, 20, 1.5, 3, 0.5, 1),
        // a cup of hot coffee
        "keep-awake" => p.Shape("M 5,11.5 H 19 V 19.5 A 5,5 0 0 1 14,24.5 H 10 A 5,5 0 0 1 5,19.5 Z", accent: true)
            .Stroke("M 19.5,14 H 20.5 A 3,3 0 0 1 20.5,20 H 19.2", 1.5).Stroke("M 9.5,3.5 Q 11.2,5.7 9.5,8 M 14.5,3.5 Q 16.2,5.7 14.5,8", 1.5, 0.6),
        // a session's card: its mark, its line and its steps
        "run-card" => p.Outline(1.5, 5, 25, 18, 4.5, 1.5, 1).Dot(8, 11, 2.2, accent: true).Box(12.5, 10, 9, 2, 1, 1)
            .Box(6, 16.5, 4.5, 2, 1, 1).Box(11.75, 16.5, 4.5, 2, 1, 1).Box(17.5, 16.5, 4.5, 2, 1, 0.3),
        _ => null,
    };

    /// An option's picture, by the setting's key and the option's value, or a page's own choice ("size", "clean.strength").
    public static Func<bool, FrameworkElement>? Option(AddonSchema? schema, string key, string value) =>
        schema?.Picture(key, value) is { } p ? on => Pic.Draw(p, on) : null;

    /// A switch's picture on its row's left (null: none).
    public static Func<bool, FrameworkElement>? Thumb(AddonSetting? item) =>
        item?.Easy?.Thumb is { } p ? on => Pic.Draw(p, on) : null;

    /// 아이콘 색 (Settings.UsageLogo): the two logos in their colours, or both in the text colour.
    public static Func<bool, FrameworkElement> Logo(string value) => value == "mono"
        ? on => new Pic(on).Dot(26, 22, 8, 0.45).Dot(46, 22, 8, 0.45).Done()
        : on => new Pic(on).Dot(26, 22, 8, color: Claude).Dot(46, 22, 8, color: Gpt).Done();

    /// 이름표 (Settings.UsageTag): the logo with no word, the account's name or its plan, then its two bars.
    public static Func<bool, FrameworkElement> Tag(string value) => value switch
    {
        "name" => on => Bars(new Pic(on).Dot(7, 22, 4.5, color: Claude).Text("Claude", 29, 22, 8.5, width: 34), 48, 20).Done(),
        "plan" => on => Bars(new Pic(on).Dot(9, 22, 4.5, color: Claude).Text("Max", 26, 22, 8.5, width: 22), 41, 24).Done(),
        _ => on => Bars(new Pic(on).Dot(16, 22, 5, color: Claude), 26, 36).Done(),
    };

    /// 홈 사용량 모양 (Settings.UsageShape): one account as each shape draws it, a little over half of its limit left.
    public static Func<bool, FrameworkElement> Shape(UsageShape shape) => shape switch
    {
        UsageShape.Number => on => new Pic(on).Text("58", 23, 17, 19, bold: false, width: 34).Box(12, 32, 48, 2.5, 1.25, 0.18).Acc(12, 32, 28, 2.5, 1.25).Box(46, 14, 14, 3, 1.5, 0.45).Box(46, 20, 10, 3, 1.5, 0.18).Done(),
        UsageShape.Edge => on => new Pic(on).Outline(9, 12, 54, 20, 10, alpha: 0.25).Stroke("M 40,12.8 H 19 A 9.2,9.2 0 0 0 19,31.2 H 40", 1.8, accent: true).Dot(20, 22, 3, 0.45).Box(27, 20.5, 14, 3, 1.5, 0.45).Box(48, 20.5, 7, 3, 1.5, 1).Done(),
        _ => on => Level(Account(new Pic(on)), GaugeShapes.Now, 23).Done(),
    };

    /// 게이지 모양 (Settings.GaugeShape): two levels one over the other, as each shape draws them.
    public static Func<bool, FrameworkElement> Gauge(GaugeShape shape) => on => Level(Level(new Pic(on), shape, 12, 9), shape, 25).Done();

    /// A level in the middle of the picture, 8 high from `y` on, with `lit` of its 13 ticks reached.
    private static Pic Level(Pic p, GaugeShape shape, double y, int lit = 7) =>
        shape == GaugeShape.Ruler ? Ticks(p, 12, y, 13, lit) : p.Box(12, y + 2, 48, 3.5, 1.75, 0.18).Acc(12, y + 2, 4 * lit, 3.5, 1.75);

    /// An account's mark, name and figure over its bar.
    private static Pic Account(Pic p) => p.Dot(15, 15, 3, 0.45).Box(21, 13.5, 14, 3, 1.5, 0.45).Box(53, 13.5, 7, 3, 1.5, 1);

    /// `count` ticks from `x` on, the first `lit` in the accent.
    private static Pic Ticks(Pic p, double x, double y, int count, int lit)
    {
        for (int i = 0; i < count; i++)
        {
            double at = x + i * 3.85;
            if (i < lit) p.Acc(at, y, 1.8, 8, 0.9);
            else p.Box(at, y, 1.8, 8, 0.9, 0.18);
        }
        return p;
    }

    /// A switch's thumb: the picture in a faint tile, 80 × 50.
    public static FrameworkElement Tile(Func<bool, FrameworkElement> draw, bool on) => new SmoothBorder
    {
        Width = 80,
        Height = 50,
        CornerRadius = Radii.Raised,
        Background = Theme.P.Raised,
        VerticalAlignment = VerticalAlignment.Center,
        Child = new Viewbox { Width = 74, Height = 44, Stretch = Stretch.Uniform, Child = draw(on) },
    };

    /// A usage logo's two bars from `x`, `w` long.
    private static Pic Bars(Pic p, double x, double w) =>
        p.Box(x, 17, w, 3.5, 1.75, 0.18).Acc(x, 17, Math.Round(w * 0.6), 3.5, 1.75).Box(x, 24, w, 3.5, 1.75, 0.18).Acc(x, 24, Math.Round(w * 0.3), 3.5, 1.75);
}
