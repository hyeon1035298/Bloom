using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Music;

namespace Bloom.Ui;

/// 플레이어 on the home (App\HomePlayer): the song's cover, its title, who plays it and where, and the keys for the last song,
/// play and the next one, laid out for its place (PlayerPlaces). It shows the song it is given and reads nothing else.
internal sealed class PlayerView : Panel
{
    private const double NoteShare = 0.36;

    private readonly NowPlaying.Song song;
    private readonly PlayerPlaces at;
    private readonly SmoothBorder cover;
    private readonly TextBlock title, second;
    private readonly TextBlock? third;
    private readonly List<(InvokeBorder Key, Point Middle)> keys = [];

    /// `press`: a key; null: a made-up song, which nothing steers.
    private PlayerView(NowPlaying.Song song, Size plate, bool opens, Action<PlayerOp>? press)
    {
        this.song = song;
        // with nothing playing it is a strip at every height, in the middle
        at = PlayerPlaces.Of(song.Has ? plate : new Size(plate.Width, Core.HomeGrid.High(2)));
        Children.Add(cover = CoverOf(song.Cover));
        if (song.Has)
        {
            title = Theme.Label(song.Title, at.TitleSize, Theme.P.Text, Theme.Semi, ellipsis: true);
            bool apart = at.ThirdAt is not null && song.App.Length > 0 && song.Artist.Length > 0;
            string both = song.App.Length > 0 && song.Artist.Length > 0 ? $"{song.App}, {song.Artist}" : song.App + song.Artist;
            second = Theme.Label(apart ? song.Artist : both, Row.HomeRest, Theme.P.TextDim, ellipsis: true);
            if (apart) Children.Add(third = Theme.Label(song.App, Row.HomeRest, Theme.P.TextFaint, ellipsis: true));
        }
        else
        {
            title = Theme.Label(Tr("재생 중인 곡 없음", "Nothing playing"), at.TitleSize, Theme.P.TextDim, ellipsis: true);
            second = Theme.Label(opens ? Tr("누르면 미니 플레이어가 열립니다", "Click to open mini player") : "", Row.HomeRest, Theme.P.TextFaint, ellipsis: true);
        }
        Children.Add(title);
        Children.Add(second);
        if (!song.Has) return;
        double skip = at.TitleSize > 14 ? PlayerPlaces.Skip : PlayerPlaces.SkipLow;
        Add(at.Previous, PlayerGlyph.Previous, Tr("이전 곡", "Previous Track"), PlayerOp.Previous, song.CanPrevious, skip, false);
        Add(at.Toggle, song.Playing ? PlayerGlyph.Pause : PlayerGlyph.Play, Tr("재생 또는 일시정지", "Play or pause"), PlayerOp.Toggle, song.CanToggle, PlayerPlaces.ToggleSize, at.Seated);
        Add(at.Next, PlayerGlyph.Next, Tr("다음 곡", "Next Track"), PlayerOp.Next, song.CanNext, skip, false);

        void Add(Point? middle, char glyph, string tip, PlayerOp op, bool on, double size, bool seated)
        {
            if (middle is not { } place) return;
            double side = seated ? PlayerPlaces.Seat : PlayerPlaces.Press;
            var key = new InvokeBorder(() => press?.Invoke(op))
            {
                Width = side,
                Height = side,
                Role = () => Radii.Control(side),
                Child = Theme.Glyph(glyph, size, op == PlayerOp.Toggle ? Theme.P.Text : Theme.P.TextDim),
                ToolTip = tip,
                IsEnabled = on,
                Opacity = on ? 1 : ButtonLook.Unusable,
            };
            if (seated) ButtonLook.Quiet(key);
            key.TakePointer(plane: !seated);
            keys.Add((key, place));
            Children.Add(key);
        }
    }

    /// HomeColumns owns the plate, including its tint. The cover stays on its tile.
    /// `open`: a press outside the keys opens the mini player. A sample song opens and steers nothing.
    public static HomeBody In(HomeSpot spot, NowPlaying.Song song, Action? open, Action<PlayerOp>? press)
    {
        int head = (int)spot.Head;
        var plate = new Size(spot.Wide, Core.HomeGrid.High(spot.Modules - head));
        FrameworkElement view = new PlayerView(song, plate, open is not null, press)
        {
            Margin = new Thickness(0, head * Core.HomeGrid.Module, 0, 0),
        };
        if (open is not null)
        {
            var all = new InvokeBorder(open) { Child = view, Role = () => Radii.Card, ToolTip = Tr("미니 플레이어 열기", "Open Mini Player") };
            all.TakePointer(plane: true);
            view = all;
        }
        return HomeBody.Filling(view);
    }

    /// The picture, or a note on a tile until one comes.
    private SmoothBorder CoverOf(ImageSource? picture)
    {
        if (picture is not null) return new SmoothBorder { CornerRadius = new CornerRadius(at.Corner), Background = CoverBrush.Of(picture) };
        return new SmoothBorder
        {
            Role = () => Radii.Tile,
            Background = Theme.P.Tile,
            Child = Theme.Glyph(PlayerGlyph.Music, Math.Round(at.Cover.Width * NoteShare), song.Has ? Theme.P.TileFg : Theme.P.TextFaint),
        };
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        cover.Measure(at.Cover.Size);
        double wide = song.Has ? at.Words.Width : Math.Max(0, availableSize.Width - at.Words.X - HomeSpot.Side);
        foreach (var words in (TextBlock?[])[title, second, third])
            if (words is not null) OnLine.Fit(words, wide);
        foreach (var (key, _) in keys) key.Measure(new Size(key.Width, key.Height));
        return new Size(double.IsFinite(availableSize.Width) ? availableSize.Width : at.Words.Right, double.IsFinite(availableSize.Height) ? availableSize.Height : 0);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double down = song.Has ? 0 : (finalSize.Height - Core.HomeGrid.High(2)) / 2; // the strip in the middle
        cover.Arrange(new Rect(at.Cover.X, at.Cover.Y + down, at.Cover.Width, at.Cover.Height));
        bool two = second.Text.Length > 0;
        OnLine.Start(title, at.Words.X, down + (two || song.Has && at.Seated ? at.TitleAt : (at.TitleAt + at.SecondAt) / 2));
        OnLine.Start(second, at.Words.X, down + at.SecondAt);
        if (third is not null) OnLine.Start(third, at.Words.X, at.ThirdAt!.Value);
        foreach (var (key, middle) in keys) OnLine.Centre(key, middle.X, middle.Y);
        return finalSize;
    }
}
