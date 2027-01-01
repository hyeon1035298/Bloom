using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The pictures in 홈 편집's drawer: a block, or a finished home, put together as the home itself is, of what the user has
/// (or of samples, Engine.HomeGlance.cs), but out of sight, and drawn small into a bitmap. A step makes one of its
/// sections; HomePictures says when. What was put together is let go of once it is drawn.
internal sealed partial class Launcher
{
    /// How often a picture waits for the icons of its rows, which come from another thread, and how long each time.
    private const int IconTries = 5;
    private static readonly TimeSpan IconWait = TimeSpan.FromMilliseconds(80);

    /// How much of a picture that runs on past its card fades out at the card's lower end, and from the card's edges to a
    /// whole home or several pieces in it, which the round corners would cut (dip on the card).
    private const double PictureFade = 26, PiecesEdge = 8;

    /// The width a block of several pieces is laid out at for its picture.
    private const double PiecesWidth = 540;

    /// The rows a block's picture shows at most.
    private const int PictureRows = 3;

    private IEnumerable<TimeSpan> DrawPicture(string id)
    {
        var tile = drawerTiles.Values.First(t => t.Shows == id);
        var card = tile.CardSize;
        var home = tile.IsHome ? HomeOf(id) : Alone(id);
        bool sample = false;
        var parts = Off(home, () => id is FinishedHome.Now or FinishedHome.Previous ? Engine.Glance(home) : Engine.Glance(home, out sample));
        if (!tile.IsHome)
            foreach (var s in parts) (s.Title, s.Note, s.Choice, s.Reload) = (null, null, null, null); // the tile says its name
        yield return TimeSpan.Zero;

        double list = homeGrid.ActualWidth > 0 ? homeGrid.ActualWidth : body.ActualWidth;
        double width = tile.IsHome ? Math.Max(list, home.Columns * HomeColumns.ColumnMin) : parts.Count > 1 ? PiecesWidth : WidthAlone(id);
        foreach (var wait in DrawParts(home, parts, tile.IsHome, card, width, picture => pictures!.Keep(id, new HomePicture(picture, sample)))) yield return wait;
    }

    /// Draws `parts`, the blocks of `home` laid out at `width`, as small as `card` holds them, a block at each step, and
    /// hands the picture over; `whole`: a home, not a block for its tile.
    private IEnumerable<TimeSpan> DrawParts(HomeState home, List<Section> parts, bool whole, Size card, double width, Action<RenderTargetBitmap> made)
    {
        double edge = whole || parts.Count > 1 ? PiecesEdge : 0, scale = (card.Width - 2 * edge) / width;
        var (stage, put) = ColumnStage(home, parts, width, whole);
        // laid out from the start as it will be drawn; the words are not hinted to pixels they will not have
        var frame = new Border { Child = stage, Width = card.Width / scale, Padding = new Thickness(edge / scale) };
        TextOptions.SetTextFormattingMode(frame, TextFormattingMode.Ideal);
        foreach (var s in parts)
        {
            Off(home, () =>
            {
                put(s);
                return true;
            });
            frame.Measure(new Size(frame.Width, double.PositiveInfinity));
            yield return TimeSpan.Zero;
        }
        frame.Arrange(new Rect(0, 0, frame.Width, frame.DesiredSize.Height));
        for (int i = 0; i < IconTries && Waits(frame); i++) yield return IconWait;
        made(Small(frame, scale, card.Height));
    }

    /// Block `key` alone on a home of one column, open, as wide and as high as it is by itself.
    private static HomeState Alone(string key)
    {
        var w = Home.Of(key)?.Copy() ?? new HomeWidget { Key = key }; // a part not on the home is not kept
        (w.On, w.Column, w.Span, w.Height, w.Collapsed) = (true, 0, null, null, false);
        if (key == Home.MostUsedKey) w.Count = null; // icons, not rows
        else if (Home.Count(w) > PictureRows) w.Count = PictureRows;
        return new HomeState([w], 1, 0.5, null);
    }

    /// The width a block of one piece is laid out at for its picture: as narrow as it can be without its names or figures
    /// being cut, so that its words can still be read at the tile's size. Plain rows give way the most.
    private static double WidthAlone(string key) => key switch
    {
        "usage" or "tokenmodels" or "tokensessions" or Home.SystemKey => HomeColumns.ColumnMin,
        "tokens" or "tokenchart" or "timers" or "aiwork" or Home.FavoritesKey or Home.MostUsedKey or "player" or LabHomeBlocks.Lab => 304,
        _ when PcPart.OnHome(key) is { } part => part.Shape switch
        {
            PcPartShape.Row => 304,
            PcPartShape.Fader => 400,
            PcPartShape.Key => 200,
            _ => part == PcPart.Mixer ? 400 : part == PcPart.Battery ? 200 : 256,
        },
        _ => 256,
    };

    /// The columns of `home`, not in the launcher, and what puts a section into them. A block alone (not `whole`) has its
    /// tile's card for a plate.
    private (FrameworkElement Stage, Action<Section> Put) ColumnStage(HomeState home, List<Section> parts, double width, bool whole)
    {
        var sheet = Home.As(home, () => new HomeSheet(parts, new Size(width, whole ? BodySize.Height : HomeGrid.High(PictureRows + 1) + 2 * HomeGrid.Ends)));
        var columns = new HomeColumns { Sheet = sheet };
        return (columns, s => Aside(() =>
        {
            var view = MakeBlock(s, sheet.Spot(s));
            var holder = new Grid { Tag = s.HomeKey, Children = { view } };
            HomeColumns.SetApart(holder, s.HomeApart);
            columns.Children.Add(holder);
            for (int k = 0; k < view.Rows; k++) view.Add(AddRow(s.Items[k]));
        }));
    }

    /// `make` makes rows that are none of the launcher's: those it has, and its strips of icons, stay what they are.
    private void Aside(Action make)
    {
        var (had, icons) = (rows.ToArray(), strips.ToArray());
        try
        {
            make();
        }
        finally
        {
            rows.Clear();
            rows.AddRange(had);
            strips.Clear();
            strips.AddRange(icons);
        }
    }

    /// A picture in it has not come yet.
    private static bool Waits(DependencyObject of)
    {
        if (of is Image { Source: null }) return true;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(of); i++)
            if (Waits(VisualTreeHelper.GetChild(of, i))) return true;
        return false;
    }

    /// `frame` drawn at `scale` of its size and at the screen's pixels, no more of it than a card `tall` high shows.
    private RenderTargetBitmap Small(Border frame, double scale, double tall)
    {
        frame.Measure(new Size(frame.Width, double.PositiveInfinity)); // an icon that came may have changed it
        double whole = Math.Max(1, frame.DesiredSize.Height), high = Math.Min(whole, tall / scale);
        frame.Arrange(new Rect(0, 0, frame.Width, whole));
        frame.UpdateLayout();
        if (high < whole)
        {
            double end = high - frame.Padding.Top;
            frame.Child.OpacityMask = new LinearGradientBrush(Colors.Black, Colors.Transparent, new Point(0, end - PictureFade / scale), new Point(0, end)) { MappingMode = BrushMappingMode.Absolute };
        }
        double pixels = VisualTreeHelper.GetDpi(this).PixelsPerDip * Theme.Scale * scale;
        var picture = new RenderTargetBitmap((int)Math.Ceiling(frame.Width * pixels), (int)Math.Ceiling(high * pixels), 96 * pixels, 96 * pixels, PixelFormats.Pbgra32);
        picture.Render(frame);
        picture.Freeze();
        return picture;
    }
}
