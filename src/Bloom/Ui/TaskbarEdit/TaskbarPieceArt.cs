using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Bloom.Addons;
using Bloom.Ai;
using Bloom.Core;

namespace Bloom.Ui;

/// The taskbar's parts drawn small for 작업표시줄 꾸미기's card, as they are on the taskbar with the settings now: the start
/// button in its look, the clock with or without its date, the usage in its shape with the first account's own number.
/// What a program would give (the song, the time) is made up.
internal static class TaskbarPieceArt
{
    /// The add-on's sizes: a bar's logo, number, length and thickness, a ring's, and the logo and number alone.
    private const double BarLogo = 14, BarFigure = 12, BarWide = 52, BarHigh = 3, RingWide = 36, RingThick = 4, RingFigure = 17, LoneLogo = 16, LoneFigure = 14;

    private const double Mark = 24, Cover = 26, FolderSize = 32, ClockSize = 15, DaySize = 12;

    /// How strong a bar's track and its filled part are in the text colour.
    private const double Track = 0.25, Filled = 0.85;

    /// What a piece's picture hangs on: another text, another picture.
    public static string Look(TaskbarPiece piece, AddonValues v) => piece.Part switch
    {
        "start" => v.Text("start.mode"),
        "clock" => $"{v.Text("tray.clock")} {v.Text("tray.clockFormat")}",
        "usage" => $"{v.Text("usage.shape")} {Settings.Current.UsageLogo} {First()}",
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
            _ => Row(Theme.Glyph(piece.Glyph, 16, Theme.P.Text), Theme.Label(piece.Part == "memory" ? "62%" : "12%", LoneFigure, Theme.P.Text)),
        };
    }

    /// A folder as the add-on draws a new one.
    public static FrameworkElement Folder() => new Image { Source = FolderIconSet.Image("folder", Theme.P.Dark), Width = FolderSize, Height = FolderSize };

    /// The usage in a shape (usage.shape's values). The island is too low for a bar, and shows its logo and number.
    public static FrameworkElement Usage(string shape, bool island = false)
    {
        var (logo, letter, kind, share) = First();
        string figure = (share * 100).ToString("0", CultureInfo.InvariantCulture) + "%";
        if (shape is "ring")
        {
            var ink = Settings.Current.UsageLogo == "mono" ? null : Theme.P.Brand(kind);
            var ring = new Grid { Children = { new RingGauge(ink ?? Theme.P.Text, RingWide, RingThick, share) } };
            ring.Children.Add(Centred(UsageLogo.Mark(logo, letter, BarLogo)));
            return Row(ring, Theme.Label(figure, RingFigure, Theme.P.Text));
        }
        if (shape is "number" || island) return Row(UsageLogo.Mark(logo, letter, LoneLogo), Theme.Label(figure, LoneFigure, Theme.P.Text));
        var words = new DockPanel { MinWidth = BarWide };
        var mark = UsageLogo.Mark(logo, letter, BarLogo);
        mark.VerticalAlignment = VerticalAlignment.Center;
        words.Children.Add(mark);
        var number = Theme.Label(figure, BarFigure, Theme.P.Text);
        number.HorizontalAlignment = HorizontalAlignment.Right;
        words.Children.Add(number);
        var bar = new Grid { Height = BarHigh, Margin = new Thickness(0, 3, 0, 0) };
        bar.Children.Add(Bar(double.NaN, Track));
        bar.Children.Add(Bar(Math.Max(BarHigh, BarWide * share), Filled));
        return new StackPanel { Width = BarWide, Children = { words, bar } };
    }

    private static SmoothBorder Bar(double wide, double strength) =>
        new() { Width = wide, HorizontalAlignment = double.IsNaN(wide) ? HorizontalAlignment.Stretch : HorizontalAlignment.Left, CornerRadius = new CornerRadius(BarHigh / 2), Background = Theme.P.Text, Opacity = strength };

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
