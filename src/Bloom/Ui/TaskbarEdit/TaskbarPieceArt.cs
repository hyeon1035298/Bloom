using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Addons;
using Bloom.Ai;
using Bloom.Core;

namespace Bloom.Ui;

/// The taskbar's parts drawn small for 작업표시줄 꾸미기's card, as they are on the taskbar with the settings now: the start
/// button in its look, the clock with or without its date, the usage in its shape with the first account's own number.
/// What a program would give (the song, the time) is made up.
internal static class TaskbarPieceArt
{
    private const double BarLogo = 14, BarFigure = TextSize.Aside, BarWide = 58, BarHigh = 4, RulerHigh = 8, AloneFigure = 14;
    private const double Mark = 24, Cover = 26, FolderSize = 32, ClockSize = 15, DaySize = 12;

    /// What a piece's picture hangs on: another text, another picture.
    public static string Look(TaskbarPiece piece, AddonValues v) => piece.Part switch
    {
        "start" => v.Text("start.mode"),
        "clock" => $"{v.Text("tray.clock")} {v.Text("tray.clockFormat")}",
        "usage" => $"{v.Text("usage.shape")} {UsageShapes.Now} {GaugeShapes.Now} {Settings.Current.UsageLogo} {First()}",
        _ => "",
    };

    public static FrameworkElement Of(TaskbarPiece piece, AddonValues v)
    {
        bool island = piece.View == TaskbarView.Island;
        return piece.Part switch
        {
            "start" => Start(v.Text("start.mode")),
            "clock" => Clock(v.Text("tray.clockFormat") == "h12", !island && v.Text("tray.clock") == "timeDate"),
            "media" => Song(),
            "usage" => Usage(v.Text("usage.shape"), island),
            _ => Row(Theme.Glyph(piece.Glyph, 16, Theme.P.Text), Theme.Label(piece.Part == "memory" ? "62%" : "12%", AloneFigure, Theme.P.Text)),
        };
    }

    /// A folder as the add-on draws a new one.
    public static FrameworkElement Folder() => new Image { Source = FolderIconSet.Image("folder", Theme.P.Dark), Width = FolderSize, Height = FolderSize };

    /// One drawing for the layout editor and the miniature taskbar in Settings. The narrow
    /// island has a number only. An explicit line or ruler overrides the shared gauge shape.
    public static FrameworkElement Usage(string shape, bool island = false, bool upright = false, Brush? ink = null)
    {
        var (logo, letter, _, share) = First();
        var kind = island ? UsageShape.Number : shape switch
        {
            "ring" => UsageShape.Edge,
            "" or "style" => UsageShapes.Now,
            _ => UsageShapes.Of(shape),
        };
        var gauge = shape switch
        {
            "line" or "bar" => GaugeShape.Line,
            "ruler" => GaugeShape.Ruler,
            _ => GaugeShapes.Now,
        };
        string figure = (share * 100).ToString("0", CultureInfo.InvariantCulture) + "%";
        var mark = Centred(UsageLogo.Mark(logo, letter, BarLogo));
        var number = Centred(Theme.Label(figure, kind == UsageShape.Number ? AloneFigure : BarFigure, ink ?? Theme.P.Text, Theme.Semi));
        number.Margin = upright ? new Thickness(0, 3, 0, 0) : new Thickness(6, 0, 0, 0);
        var pair = new StackPanel
        {
            Orientation = upright ? Orientation.Vertical : Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { mark, number },
        };
        if (kind == UsageShape.Number) return pair;
        if (kind == UsageShape.Edge)
        {
            pair.Margin = upright ? new Thickness(4, 5, 4, 5) : new Thickness(9, 0, 9, 0);
            var edge = new EdgeGauge(() => new CornerRadius(upright ? 10 : Radii.Capsule)) { Share = share };
            return new Grid { MinHeight = upright ? 44 : 28, Children = { edge, pair } };
        }
        var bar = new GaugeBar(gauge == GaugeShape.Line ? BarHigh : RulerHigh)
        {
            Share = share,
            Preview = gauge,
            Margin = new Thickness(0, 4, 0, 0),
        };
        return new StackPanel { MinWidth = upright ? 30 : BarWide, Children = { pair, bar } };
    }

    private static FrameworkElement Start(string mode) => mode == "windows"
        ? new Viewbox { Width = Mark, Height = Mark, Child = new Pic(true, 12, 12).Windows(6, 6, 5, 1).Done() }
        : Launcher.FlowerImage((int)Mark);

    private static FrameworkElement Clock(bool twelve, bool date)
    {
        var time = Theme.Label(AddonPreviews.Clock(twelve), ClockSize, Theme.P.Text);
        if (!date) return time;
        time.HorizontalAlignment = HorizontalAlignment.Right;
        var day = Theme.Label(AddonPreviews.Day, DaySize, Theme.P.TextDim);
        day.HorizontalAlignment = HorizontalAlignment.Right;
        return new StackPanel { Children = { time, day } };
    }

    private static StackPanel Song() => Row(new SmoothBorder
    {
        Width = Cover,
        Height = Cover,
        CornerRadius = new CornerRadius(7),
        Background = Theme.P.Accent,
        Child = Centred(Theme.Glyph(AddonPreviews.ChipGlyph("island.showMedia"), 12, Theme.P.AccentInk)),
    }, Theme.Label(AddonPreviews.Song, 13, Theme.P.Text));

    private static StackPanel Row(FrameworkElement mark, FrameworkElement words)
    {
        mark.VerticalAlignment = words.VerticalAlignment = VerticalAlignment.Center;
        words.Margin = new Thickness(8, 0, 0, 0);
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { mark, words } };
    }

    private static FrameworkElement Centred(FrameworkElement e)
    {
        e.HorizontalAlignment = HorizontalAlignment.Center;
        e.VerticalAlignment = VerticalAlignment.Center;
        return e;
    }

    /// The first account the taskbar has a limit of, as it shows it: what is used, or what is left. A made-up Claude
    /// account while there is none.
    private static (string? logo, string letter, string? kind, double share) First()
    {
        foreach (var card in AiUsage.Accounts)
        {
            var a = AiAccounts.Find(card.Id);
            if ((card.Kind ?? a?.Kind) is not { } kind || UsageExport.BarLimit(card, a ?? new AiAccount()) is not { } limit) continue;
            return (a is null ? OfficialLogos.For(kind) : UsageIcons.Shown(a), UsageLogo.Letter(card.Name, kind), kind, Shown(limit.Percent));
        }
        return (OfficialLogos.For("claude"), "C", "claude", Shown(62));
    }

    private static double Shown(double used) => Math.Clamp((Settings.Current.UsageLeft ? 100 - used : used) / 100, 0, 1);
}
