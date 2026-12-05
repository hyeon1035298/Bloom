using System.Windows;

namespace Bloom.Ui;

/// The look buttons share (and keys that are on): a raised fill, lighter under the pointer; in the dark theme a light
/// line along its top, in the light theme a hairline round it and a darker line along its bottom (white on a light
/// card needs an edge). The brushes change with the theme, so one look serves both. 이슬 draws it as a lighter face on
/// the glass with a light line along its top (DewInk.Ctl) and, in the light theme only, the same hairline
/// (DewInk.CtlEdge); the edge keeps its room, so sizes stay.
internal static class ButtonLook
{
    public static T Apply<T>(T b, bool hover = true) where T : SmoothBorder => Apply(b, Theme.P, hover);

    /// In another palette's colours (the island keeps its own black or white, whatever Bloom's theme).
    public static T Apply<T>(T b, Palette p, bool hover = true) where T : SmoothBorder
    {
        b.BorderThickness = new Thickness(1);
        b.Look = x => Paint(x, p, false);
        if (hover)
        {
            b.MouseEnter += (_, _) => Paint(b, p, true);
            b.MouseLeave += (_, _) => Paint(b, p, false);
        }
        return b;
    }

    private static void Paint(SmoothBorder b, Palette p, bool hover)
    {
        if (UiStyle.Dew)
        {
            b.Background = hover ? p.Dew.CtlHover : p.Dew.Ctl;
            b.BorderBrush = p.Dew.CtlEdge;
            b.TopLine = p.Dew.In;
            b.BottomLine = null;
            return;
        }
        b.Background = hover ? p.BtnHover : p.Btn;
        b.BorderBrush = p.BtnEdge;
        b.TopLine = p.BtnTop;
        b.BottomLine = p.BtnBottom;
    }
}
