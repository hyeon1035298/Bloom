using System;
using System.Windows;

namespace Bloom.Ui;

/// Where each part of the mini player goes in a window of any size: the dial standing over its words and keys, or lying
/// beside them where the window is too low for that, or the queue's screen. A part without a place is not shown.
internal sealed class PlayerPlan
{
    /// From the window's edge to what lies in it, and the top line, whose keys are Small.
    public const double Edge = 12, Small = GlassFrame.WholeButtonSize, Top = Edge + Small;
    private const double TopGap = 6;

    /// The keys at the foot of the queue's screen, and where that screen has everything it is drawn for.
    public const double FootHigh = 32, ListHigh = 562;

    /// Below this the top line's keys would lie on each other.
    public static readonly Size Least = new(180, 140);

    private readonly Rect?[] places = new Rect?[Enum.GetValues<PlayerPart>().Length];

    public Rect? this[PlayerPart part]
    {
        get => places[(int)part];
        private set => places[(int)part] = value is { Width: > 0, Height: > 0 } ? value : null;
    }

    /// The cover is the dial's, and the words under it are in the middle.
    public bool Round { get; private set; }
    public bool Middle { get; private set; }

    public double TitleSize { get; private set; } = 21;
    public double ArtistSize { get; private set; } = 14;

    private PlayerPlan()
    {
    }

    public static PlayerPlan Of(PlayerRoom room)
    {
        var plan = new PlayerPlan();
        plan.TopLine(room);
        if (room.List)
        {
            if (room.High >= RoomyFrom) plan.Listed(room);
            else plan.ListedLow(room);
        }
        else if (!plan.Standing(room, Roomy, RoomyDisc) && !plan.Standing(room, Close, LeastDisc)) plan.Lying(room);
        return plan;
    }

    private void TopLine(PlayerRoom room)
    {
        double left = Edge, right = room.Wide - Edge - room.Window.Width;
        this[PlayerPart.Window] = new(Math.Max(0, right), Edge, room.Window.Width, Small);
        if (room.List)
        {
            this[PlayerPart.Back] = new(left, Edge, Small, Small);
            left += Small + TopGap;
        }
        double wide = Math.Min(room.Source.Width, right - TopGap - left);
        if (wide >= Math.Min(room.Source.Width, LeastSource)) this[PlayerPart.Source] = new(left, Edge, wide, Small);
    }

    /// Less of the app's name than this says nothing.
    private const double LeastSource = 48;

    // ── the dial over its words ─────────────────────────────────────────────────────────────────
    /// The heights of what stands with the dial, from the top line down, and the sizes of the words.
    private readonly record struct Heights(double Above, double Below, double Title, double Artist, double Gap, double Before, double Keys, double Foot, double TitleSize, double ArtistSize)
    {
        public double WithoutDisc => Top + Above + Below + Title + Artist + Gap + TimeHigh + Before + Keys + Foot;
    }

    private static readonly Heights Roomy = new(16, 14, 28, 20, 6, 14, 46, 12, 21, 14), Close = new(8, 8, 26, 18, 2, 8, 42, 8, 18, 13);
    private const double TimeHigh = 16, NoteGap = 4;

    /// The disc's size: up to which it grows, below which the roomy heights give way to the close ones, and those to the dial
    /// lying beside its words.
    private const double MostDisc = 280, RoomyDisc = 120, LeastDisc = 84;

    /// The cover and the play key as parts of the disc, and how large that key is at least and at most.
    private const double Cover = 164.0 / 204, PlayPart = 68.0 / 204, LeastPlay = 36, MostPlay = 76;

    /// Beside the disc: the keys, and how far from it their middle goes at most.
    private const double Side = 40, SideGap = 14, SideReach = 34;

    /// In a narrow window the keys beside the disc are smaller, and in a narrower one they stand beside the time.
    private const double Narrow = 260, SideNarrow = 32, SideGapNarrow = 10, Narrowest = 220;

    /// The words and the keys' plate get no wider than this.
    private const double MostWide = 380;

    private bool Standing(PlayerRoom room, Heights at, double leastDisc)
    {
        bool narrowest = room.Wide < Narrowest;
        double side = room.Wide < Narrow ? SideNarrow : Side, sideGap = room.Wide < Narrow ? SideGapNarrow : SideGap;
        double time = narrowest ? SideNarrow : TimeHigh, note = room.Note.Height > 0 ? room.Note.Height + NoteGap : 0;
        double rest = at.WithoutDisc - TimeHigh + time + note;
        double disc = Even(Math.Min(Math.Min(room.High - rest, MostDisc), room.Wide - 2 * (narrowest ? Edge : side + sideGap)));
        if (disc < leastDisc) return false;

        (Round, Middle, TitleSize, ArtistSize) = (true, true, at.TitleSize, at.ArtistSize);
        double middle = room.Wide / 2, y = Top + at.Above + Math.Floor((room.High - rest - disc) / 2);
        Disc(middle, y + disc / 2, disc);
        if (!narrowest)
        {
            double reach = disc / 2 + Math.Min((room.Wide - disc) / 4, SideReach);
            this[PlayerPart.Previous] = Square(middle - reach, y + disc / 2, side);
            this[PlayerPart.Next] = Square(middle + reach, y + disc / 2, side);
        }

        double wide = Math.Min(room.Wide - 2 * (narrowest ? Edge : 2 * Edge), MostWide), left = middle - wide / 2;
        y += disc + at.Below;
        this[PlayerPart.Title] = new(left, y, wide, at.Title);
        y += at.Title;
        if (room.Artist)
        {
            this[PlayerPart.Artist] = new(left, y, wide, at.Artist);
            y += at.Artist;
        }
        if (note > 0)
        {
            this[PlayerPart.Note] = new(left, y + NoteGap, wide, room.Note.Height);
            y += note;
        }
        if (room.Find.Width > 0) this[PlayerPart.Find] = new(middle - Math.Min(room.Find.Width, wide) / 2, y + at.Gap + 2, Math.Min(room.Find.Width, wide), room.Find.Height);
        else
        {
            y += at.Gap;
            if (narrowest)
            {
                this[PlayerPart.Previous] = new(Edge, y, side, side);
                this[PlayerPart.Next] = new(room.Wide - Edge - side, y, side, side);
                left = Edge + side;
                wide = room.Wide - 2 * left;
            }
            if (room.Time) this[PlayerPart.Time] = new(left, y + (time - TimeHigh) / 2, wide, TimeHigh);
        }
        wide = Math.Min(room.Wide - 2 * Edge, MostWide);
        Keys(room, new(middle - wide / 2, room.High - at.Foot - at.Keys, wide, at.Keys));
        return true;
    }

    private void Disc(double x, double y, double disc)
    {
        this[PlayerPart.Ring] = Square(x, y, disc);
        this[PlayerPart.Art] = Square(x, y, Even(disc * Cover));
        this[PlayerPart.Play] = Square(x, y, Even(Math.Clamp(disc * PlayPart, LeastPlay, MostPlay)));
    }

    private static Rect Square(double x, double y, double size) => new(x - size / 2, y - size / 2, size, size);

    /// Two circles round one middle both lie on whole pixels.
    private static double Even(double size) => 2 * Math.Floor(size / 2);

    /// The plate's own edge, how large a key on it gets, and what the volume's number takes.
    private const double PlateEdge = 4, KeyWide = 44, LevelWide = 40, SliderGap = 6;

    /// What there is to press, on one plate, each in the middle of its even share.
    private void Keys(PlayerRoom room, Rect plate)
    {
        this[PlayerPart.Plate] = plate;
        double high = plate.Height - 2 * PlateEdge, y = plate.Y + PlateEdge, from = plate.X + PlateEdge, wide = plate.Width - 2 * PlateEdge;
        if (room is { Loud: true, Volume: true })
        {
            double key = Math.Min(KeyWide, wide / 4), level = Math.Min(LevelWide, wide / 4);
            this[PlayerPart.Volume] = new(from, y, key, high);
            this[PlayerPart.Slider] = new(from + key + SliderGap, y, wide - key - level - 2 * SliderGap, high);
            this[PlayerPart.Level] = new(from + wide - level, y, level, high);
            return;
        }
        ReadOnlySpan<(PlayerPart part, bool on)> all =
            [(PlayerPart.Shuffle, room.Shuffle), (PlayerPart.Queue, true), (PlayerPart.Volume, room.Volume), (PlayerPart.Output, room.Output), (PlayerPart.Repeat, room.Repeat)];
        int count = 0;
        foreach (var (_, on) in all)
            if (on) count++;
        double share = wide / count, size = Math.Min(share, KeyWide);
        int at = 0;
        foreach (var (part, on) in all)
            if (on) this[part] = new(from + share * at++ + (share - size) / 2, y, size, high);
    }

    // ── the dial beside its words ───────────────────────────────────────────────────────────────
    private const double LyingDisc = 200, LyingPart = 0.42, LyingTitle = 22, LyingArtist = 18, LyingKeys = 36, LyingGap = 6;

    private void Lying(PlayerRoom room)
    {
        (Round, TitleSize, ArtistSize) = (true, 16, 13);
        double top = Top + LyingGap, high = room.High - top - Edge;
        double disc = Even(Math.Min(Math.Min(high, room.Wide * LyingPart), LyingDisc));
        Disc(Edge + disc / 2, top + high / 2, disc);

        double gap = room.Wide < Narrowest ? 8 : 16, left = Edge + disc + gap, wide = room.Wide - Edge - left, key = SideNarrow;
        double words = LyingTitle + key + LyingGap;
        bool second = (room.Artist || room.Note.Height > 0) && high >= words + LyingArtist;
        if (second) words += LyingArtist;
        bool keys = high >= words + LyingGap + LyingKeys;
        double y = top + Math.Floor((high - words - (keys ? LyingGap + LyingKeys : 0)) / 2);
        this[PlayerPart.Title] = new(left, y, wide, LyingTitle);
        y += LyingTitle;
        if (second)
        {
            this[room.Note.Height > 0 ? PlayerPart.Note : PlayerPart.Artist] = new(left, y, wide, LyingArtist);
            y += LyingArtist;
        }
        y += LyingGap;
        if (room.Find.Width > 0) this[PlayerPart.Find] = new(left, y, Math.Min(room.Find.Width, wide), Math.Min(room.Find.Height, key));
        else
        {
            this[PlayerPart.Previous] = new(left, y, key, key);
            this[PlayerPart.Next] = new(left + key + PlateEdge, y, key, key);
            double from = left + 2 * (key + PlateEdge) + PlateEdge, to = left + wide;
            if (!keys && to - from >= key)
            {
                this[PlayerPart.Queue] = new(to - key, y, key, key);
                to -= key + PlateEdge;
            }
            if (room.Time && to - from >= LeastTime) this[PlayerPart.Time] = new(from, y + (key - TimeHigh) / 2, to - from, TimeHigh);
        }
        if (keys) Keys(room, new(left, y + key + LyingGap, Math.Min(wide, MostWide), LyingKeys));
    }

    /// "1:14 / 3:32".
    private const double LeastTime = 70;

    // ── the queue's screen ──────────────────────────────────────────────────────────────────────
    /// From this height on it has the song's own line over the keys.
    private const double RoomyFrom = 410;

    /// The song's line, its cover, and from the window's edge to them; the keys under it; the line of its position.
    private const double Inset = 16, Now = 52, NowTitle = 24, NowArtist = 18, KeyGap = 10, Skip = 44, PlayList = 64, SeekGap = 10;

    /// Round the line of the lists' names, and how small the keys over it get before those at the ends give way.
    private const double TabGap = 8, ListGap = 6, LeastSkip = 32, LeastMode = 28, LeastGap = 2;

    private void Listed(PlayerRoom room)
    {
        (TitleSize, ArtistSize) = (18, 13);
        double y = Top + Edge, words = Inset + Now + Edge;
        this[PlayerPart.Art] = new(Inset, y, Now, Now);
        double high = room.Artist ? NowTitle + NowArtist : NowTitle, at = y + (Now - high) / 2;
        this[PlayerPart.Title] = new(words, at, Math.Max(0, room.Wide - words - Inset), NowTitle);
        if (room.Artist) this[PlayerPart.Artist] = new(words, at + NowTitle, Math.Max(0, room.Wide - words - Inset), NowArtist);
        y += Now + Edge;
        if (room.Note.Height > 0)
        {
            this[PlayerPart.Note] = new(Inset, y - NoteGap, room.Wide - 2 * Inset, room.Note.Height);
            y += room.Note.Height + NoteGap;
        }

        // 섞기, 이전, 재생, 다음, 반복: play in the middle whichever of the others there are
        double middle = room.Wide / 2, half = middle - Edge, play = Math.Min(PlayList, 2 * half - 2 * (LeastSkip + LeastGap)), mid = y + PlayList / 2;
        this[PlayerPart.Play] = Square(middle, mid, Even(play));
        double beside = half - play / 2;
        bool modes = beside >= LeastSkip + LeastMode + 2 * LeastGap;
        double part = modes ? Math.Clamp((beside - 2 * KeyGap) / (Skip + Side), LeastSkip / Skip, 1) : Math.Min(1, (beside - LeastGap) / Skip);
        double skip = Math.Floor(Skip * part), mode = modes ? Math.Floor(Side * part) : 0;
        double gap = Math.Clamp((beside - skip - mode) / (modes ? 2 : 1), 0, KeyGap), x = play / 2 + gap + skip / 2;
        this[PlayerPart.Previous] = Square(middle - x, mid, skip);
        this[PlayerPart.Next] = Square(middle + x, mid, skip);
        if (modes)
        {
            x += skip / 2 + gap + mode / 2;
            if (room.Shuffle) this[PlayerPart.Shuffle] = Square(middle - x, mid, mode);
            if (room.Repeat) this[PlayerPart.Repeat] = Square(middle + x, mid, mode);
        }
        y += PlayList + TabGap;
        SeekLine(room, y);
        y += SeekBar.High + TabGap;
        Lists(room, y, foot: true);
    }

    private void SeekLine(PlayerRoom room, double y)
    {
        double left = Inset, right = room.Wide - Inset;
        if (room.Time)
        {
            this[PlayerPart.Clock] = new(left, y + (SeekBar.High - TimeHigh) / 2, room.Clock.Width, TimeHigh);
            this[PlayerPart.Left] = new(right - room.Left.Width, y + (SeekBar.High - TimeHigh) / 2, room.Left.Width, TimeHigh);
            left += room.Clock.Width + SeekGap;
            right -= room.Left.Width + SeekGap;
        }
        this[PlayerPart.Bar] = new(left, y, Math.Max(0, right - left), SeekBar.High);
    }

    /// The list goes on so far into the window's edge, for its scroll bar beside the rows.
    public const double ScrollSide = Edge - 1;

    /// How wide the lists' names may be beside what stands at the end of their line.
    public static double TabsRoom(PlayerRoom room) =>
        Math.Max(0, room.Wide - 2 * Edge - (room.Count.Width > 0 ? room.Count.Width + TopGap : 0) - (room.Clear ? Small : 0));

    /// The lists' names, the list and, where there is room for it, what the sound comes out of and how loud.
    private void Lists(PlayerRoom room, double y, bool foot)
    {
        double wide = room.Wide - 2 * Edge, end = room.Wide - Edge;
        this[PlayerPart.Tabs] = new(Edge, y, TabsRoom(room), room.Tabs.Height);
        if (room.Clear) this[PlayerPart.Clear] = new(end - Small, y, Small, Small);
        if (room.Count.Width > 0) this[PlayerPart.Count] = new(end - (room.Clear ? Small + TopGap : 0) - room.Count.Width, y + (Small - room.Count.Height) / 2, room.Count.Width, room.Count.Height);
        y += Math.Max(room.Tabs.Height, room.Clear ? Small : 0) + ListGap;
        double bottom = room.High - Edge;
        if (foot && (room.Volume || room.Output))
        {
            bottom -= FootHigh;
            double from = Edge + SoundInset;
            if (room.Output)
            {
                double device = Math.Min(room.Device.Width, room.Volume ? wide * DevicePart : wide);
                this[PlayerPart.Device] = new(end - device, bottom, device, FootHigh);
                end -= device + Edge;
            }
            if (room.Volume)
            {
                this[PlayerPart.Sound] = new(from, bottom, SoundWide, FootHigh);
                from += SoundWide + SeekGap;
                this[PlayerPart.Slider] = new(from, bottom, Math.Max(0, end - from), FootHigh);
            }
            bottom -= TabGap;
        }
        this[PlayerPart.List] = new(Edge, y, wide + ScrollSide, Math.Max(0, bottom - y));
    }

    /// The sign before the slider stands where the rows over it have their number (PlayerTool.SongRow).
    private const double SoundInset = 14, SoundWide = 18, DevicePart = 0.46;

    /// In a low window: the cover, the song and the keys on one line, and below that only what still has room.
    private const double LowNow = 44, LowCover = 40, LowPlay = 44, LowSkip = 36, LowGap = 4, LowCoverFrom = 270, LowFootFrom = 330, LowSeekFrom = 250, LowNowFrom = 190, LeastTitle = 40;

    private void ListedLow(PlayerRoom room)
    {
        (TitleSize, ArtistSize) = (14.5, 12.5);
        double y = Top + LowGap;
        if (room.High >= LowNowFrom)
        {
            double left = Inset, end = room.Wide - Edge, mid = y + LowNow / 2, keys = LowPlay + 2 * (LowSkip + LowGap);
            this[PlayerPart.Next] = Square(end - LowSkip / 2, mid, LowSkip);
            this[PlayerPart.Play] = Square(end - LowSkip - LowGap - LowPlay / 2, mid, LowPlay);
            this[PlayerPart.Previous] = Square(end - keys + LowSkip / 2, mid, LowSkip);
            if (room.Wide >= LowCoverFrom)
            {
                this[PlayerPart.Art] = Square(left + LowCover / 2, mid, LowCover);
                left += LowCover + SeekGap;
            }
            double wide = end - keys - LowGap - left, high = room.Artist ? 2 * NowArtist + 2 : NowArtist + 2;
            if (wide >= LeastTitle)
            {
                this[PlayerPart.Title] = new(left, mid - high / 2, wide, NowArtist + 2);
                if (room.Artist) this[PlayerPart.Artist] = new(left, mid - high / 2 + NowArtist + 2, wide, NowArtist);
            }
            y += LowNow + LowGap;
            if (room.High >= LowSeekFrom)
            {
                SeekLine(room, y);
                y += SeekBar.High + LowGap;
            }
        }
        Lists(room, y, foot: room.High >= LowFootFrom);
    }
}
