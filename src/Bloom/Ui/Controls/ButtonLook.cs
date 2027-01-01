using System;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// The looks buttons share (and keys that are on): one plain fill, a step further under the pointer. Apply: a button.
/// Quiet: beside a primary button, a tile. Chip: a small control on the window itself (the search line's chips, the footer's
/// button); OnFrame: a button of its own there; both a piece of the glass where the style has those (FramePiece). The
/// brushes change with the theme, so one look serves both.
internal static class ButtonLook
{
    private enum Kind
    {
        Raised,
        Quiet,
        OnPlane,
        Chip,
        OnFrame,
    }

    public static T Apply<T>(T b, bool hover = true) where T : SmoothBorder => Apply(b, Theme.P, hover);

    /// In another palette's colours (the island keeps its own black or white, whatever Bloom's theme).
    public static T Apply<T>(T b, Palette p, bool hover = true) where T : SmoothBorder => Give(b, p, hover, Kind.Raised);

    /// What a button is dimmed to while it cannot be pressed.
    public const double Unusable = 0.45;

    public static T Quiet<T>(T b) where T : SmoothBorder => Give(b, Theme.P, true, Kind.Quiet);

    /// Quiet on the plane of a chosen thing (Palette.Selected), a step past that plane.
    public static T OnPlane<T>(T b) where T : SmoothBorder => Give(b, Theme.P, true, Kind.OnPlane);

    public static T Chip<T>(T b) where T : SmoothBorder => Give(b, Theme.P, true, Kind.Chip);

    public static T OnFrame<T>(T b) where T : SmoothBorder => Give(b, Theme.P, true, Kind.OnFrame);

    /// A button that is on or off, as `on` says each time it is painted (Restyle once that changed): on, it has the plane of
    /// a key that is on (DeskInk.Picked), whose ink is what it holds' to take.
    public static T Toggle<T>(T b, Func<bool> on) where T : SmoothBorder
    {
        void Now(bool hover)
        {
            Paint(b, Theme.P, hover, Kind.Raised);
            if (on()) b.Background = Theme.P.Desk.Picked;
        }
        b.BorderThickness = new Thickness(1);
        b.Look = _ => Now(b.IsMouseOver);
        ButtonPress.On(b, over =>
        {
            Now(over);
            SelectedTone.Rested(b);
        });
        return b;
    }

    /// A chip's look or a button's painted once, `lit` as under the pointer: for one that stays so while what it opened is
    /// open.
    public static void Chip(SmoothBorder b, bool lit) => Paint(b, Theme.P, lit, Kind.Chip);
    public static void Button(SmoothBorder b, bool lit) => Paint(b, Theme.P, lit, Kind.Raised);

    /// The ground of a tile among others that stand apart, each on or off: on, a segmented choice's plane; off, a faint one.
    public static Brush Tile(bool on, bool hover) => on ? Theme.P.SegOn : hover ? Theme.P.BtnHover : Theme.P.Tile;

    private static T Give<T>(T b, Palette p, bool hover, Kind kind) where T : SmoothBorder
    {
        b.BorderThickness = new Thickness(1);
        if (kind == Kind.Raised && b.BorderBrush is null) b.BorderBrush = p.Edge;
        b.Look = x =>
        {
            Paint(x, p, hover && x.IsMouseOver, kind);
            SelectedTone.Rested(x);
        };
        if (hover)
        {
            ButtonPress.On(b, over =>
            {
                Paint(b, p, over, kind);
                SelectedTone.Rested(b);
            }, look: p);
        }
        return b;
    }

    /// The answer Enter takes in a question, where the accent does not already say so.
    public static void Ring(SmoothBorder b, bool on)
    {
        b.BorderBrush = on ? Theme.P.Text : null;
        b.BorderThickness = new Thickness(on ? 1.5 : 1);
    }

    public static void Primary(SmoothBorder b, Palette p, bool danger = false)
    {
        void PaintTone(bool over)
        {
            bool hot = over && !p.ContrastTheme;
            b.Background = danger ? hot ? p.DangerOver : p.DangerFill : hot ? p.MainOver : p.Main;
        }
        PaintTone(false);
        ButtonPress.On(b, PaintTone, look: p);
    }

    private static void Paint(SmoothBorder b, Palette p, bool hover, Kind kind)
    {
        if (kind is Kind.Chip or Kind.OnFrame && FramePiece.Dress(b, hover)) return;
        b.Background = kind switch
        {
            Kind.OnPlane => hover ? p.TileOnHover : p.TileOn,
            _ when hover => p.BtnHover,
            Kind.Chip => p.Chip,
            Kind.Quiet or Kind.OnFrame => p.Tile,
            _ => p.Btn,
        };
    }
}
