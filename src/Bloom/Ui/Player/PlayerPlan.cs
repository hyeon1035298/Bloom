using System;
using System.Windows;

namespace Bloom.Ui;

/// Where each part of the mini player goes in a window of any size: on one sheet the cover over its words, its position and
/// its keys, or beside them where the window is too low for that; or the queue's screen, which has the sheet and the lists
/// side by side where both have room. A part without a place is not shown.
internal sealed class PlayerPlan
{
    /// From the window's edge to what lies in it, and the top line, whose keys are Small.
    public const double Edge = 12, Small = GlassFrame.WholeButtonSize, Top = Edge + Small;
    private const double TopGap = 6;

    /// The keys at the foot of the queue's screen, and where that screen has everything it is drawn for.
    public const double FootHigh = 32, ListHigh = 562;

    /// Below this the top line's keys would lie on each other.
    public static readonly Size Least = new(180, 140);

    /// The sheet stays this far from the window's edges, and begins here under the top line.
    private const double SheetEdge = 8, SheetTop = Top + TopGap;

    private readonly Rect?[] places = new Rect?[Enum.GetValues<PlayerPart>().Length];

    public Rect? this[PlayerPart part]
    {
        get => places[(int)part];
        private set => places[(int)part] = value is { Width: > 0, Height: > 0 } ? value : null;
    }

    /// The words under the cover are in the middle.
    public bool Middle { get; private set; }

    public double TitleSize { get; private set; } = 15;
    public double ArtistSize { get; private set; } = TextSize.Aside;

    private PlayerPlan()
    {
    }

    /// The launcher's page has the song and the lists side by side as soon as there is room for both, with the way to files
    /// in the empty queue.
    public static PlayerRoom Shown(PlayerRoom room) => room.Hosted && Paired(room) ? room with { List = true, Find = default } : room;

    public static PlayerPlan Of(PlayerRoom room)
    {
        var plan = new PlayerPlan();
        if (!room.Hosted || !room.List || !Paired(room)) plan.TopLine(room);
        if (!room.List) plan.Song(room, new(SheetEdge, SheetTop, room.Wide - 2 * SheetEdge, room.High - SheetTop - SheetEdge));
        else if (Paired(room)) plan.Pair(room);
        else if (room.High >= RoomyFrom) plan.Listed(room);
        else plan.ListedLow(room);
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
        if (wide > 0 && wide >= Math.Min(room.Source.Width, LeastSource)) this[PlayerPart.Source] = new(left, Edge, wide, Small);
    }

    /// Less of the app's name than this says nothing.
    private const double LeastSource = 48;

    private static Rect Square(double x, double y, double size) => new(x - size / 2, y - size / 2, size, size);

    /// Two squares round one middle both lie on whole pixels.
    private static double Even(double size) => 2 * Math.Floor(size / 2);

    // ── the song on its sheet ───────────────────────────────────────────────────────────────────
    /// The heights on the sheet from its top down, but for the cover's: over it and under it, the words, over the rail, over
    /// the keys, those, over the volume's row and under it. With them the sizes of the words and the least cover they are for.
    private readonly record struct Heights(double Above, double Below, double Title, double Artist, double Rail, double Keys, double Play, double Row, double Foot, double TitleSize, double ArtistSize, double Cover)
    {
        public double WithoutCover => Above + Below + Title + Artist + Rail + SeekBar.High + TimeHigh + Keys + Play + Row + RowHigh + Foot;
    }

    private static readonly Heights Large = new(24, 22, 30, 22, 10, 14, 36, 56, 24, 21, 13, 190), Roomy = new(15, 14, 22, 20, 2, 10, 36, 21, 11, 15, TextSize.Aside, 84), Close = new(10, 8, 20, 18, 0, 4, 34, 6, 6, 14, 12, 60);
    private const double TimeHigh = 16, NoteGap = 4, RowHigh = 32, MostCover = 300;

    /// From the sheet's sides to the words and the rail, which get no wider than this.
    private const double In = 18, InNarrow = 10, NarrowSheet = 200, MostWide = 440;

    /// The hairline over the volume's row, where there is that much room for it.
    private const double RuleIn = 15, RuleOver = 22, RuleFrom = 40;

    private static double Inset(double sheet) => sheet < NarrowSheet ? InNarrow : In;

    /// How wide a note may be on the sheet.
    public static double NoteRoom(PlayerRoom room)
    {
        double sheet = room.List && Paired(room) ? PairSheet(room).Width : room.Wide - 2 * SheetEdge;
        return Math.Max(0, Math.Min(sheet - 2 * Inset(sheet), MostWide));
    }

    private void Song(PlayerRoom room, Rect sheet)
    {
        this[PlayerPart.Sheet] = sheet;
        if (!Standing(room, sheet, Large) && !Standing(room, sheet, Roomy) && !Standing(room, sheet, Close)) Lying(room, sheet);
    }

    private bool Standing(PlayerRoom room, Rect sheet, Heights at)
    {
        double note = room.Note.Height > 0 ? room.Note.Height + NoteGap : 0, rest = at.WithoutCover + note, inset = Inset(sheet.Width);
        double cover = Even(Math.Min(Math.Min(sheet.Height - rest, MostCover), sheet.Width - 2 * inset));
        if (cover < at.Cover) return false;

        (Middle, TitleSize, ArtistSize) = (true, at.TitleSize, at.ArtistSize);
        // what is left over lies round everything but the volume, which keeps to the foot
        double middle = sheet.X + sheet.Width / 2, left = sheet.Height - rest - cover, y = sheet.Y + at.Above + Math.Floor(left / 2);
        this[PlayerPart.Art] = new(middle - cover / 2, y, cover, cover);
        y += cover + at.Below;
        double wide = Math.Min(sheet.Width - 2 * inset, MostWide), from = middle - wide / 2;
        this[PlayerPart.Title] = new(from, y, wide, at.Title);
        y += at.Title;
        if (room.Artist)
        {
            this[PlayerPart.Artist] = new(from, y, wide, at.Artist);
            y += at.Artist;
        }
        if (note > 0)
        {
            this[PlayerPart.Note] = new(from, y + NoteGap, wide, room.Note.Height);
            y += note;
        }
        y += at.Rail;
        if (room.Find.Width > 0)
        {
            double find = Math.Min(room.Find.Width, wide);
            this[PlayerPart.Find] = new(middle - find / 2, y + 2, find, Math.Min(room.Find.Height, SeekBar.High + TimeHigh));
        }
        else
        {
            this[PlayerPart.Bar] = new(from, y, wide, SeekBar.High);
            if (room.Time) Times(room, from, from + wide, y + SeekBar.High);
        }
        y += SeekBar.High + TimeHigh + at.Keys;
        Transport(room, middle, y + at.Play / 2, sheet.Width / 2 - SheetEdge, at.Play);

        double row = sheet.Bottom - at.Foot - RowHigh;
        if (row - y - at.Play >= RuleFrom) this[PlayerPart.Rule] = new(sheet.X + RuleIn, row - RuleOver, sheet.Width - 2 * RuleIn, 1);
        VolumeRow(room, new(sheet.X, row, sheet.Width, RowHigh));
        return true;
    }

    /// The time played and the song's length, under the ends of its rail.
    private void Times(PlayerRoom room, double left, double right, double y)
    {
        this[PlayerPart.Clock] = new(left, y, room.Clock.Width, TimeHigh);
        this[PlayerPart.Left] = new(right - room.Left.Width, y, room.Left.Width, TimeHigh);
    }

    /// The keys beside play, how large they get, and the most between two.
    private const double Skip = 32, KeyGap = 19;

    /// 섞기, 이전, 재생, 다음, 반복 round one middle, play in it whichever of the others there are; `half`: the room on either
    /// side of it.
    private void Transport(PlayerRoom room, double middle, double y, double half, double play)
    {
        this[PlayerPart.Play] = Square(middle, y, play);
        double beside = half - play / 2, key = Math.Min(Skip, Math.Floor(beside / 2) - 1), gap = Math.Clamp((beside - 2 * key) / 2, 0, KeyGap);
        double x = play / 2 + gap + key / 2;
        this[PlayerPart.Previous] = Square(middle - x, y, key);
        this[PlayerPart.Next] = Square(middle + x, y, key);
        x += key + gap;
        if (room.Shuffle) this[PlayerPart.Shuffle] = Square(middle - x, y, key);
        if (room.Repeat) this[PlayerPart.Repeat] = Square(middle + x, y, key);
    }

    /// The volume's row: from the sheet's side to the sign, to the rail and, at its other end, to the keys; those; the number;
    /// and the least rail that is worth its place.
    private const double SoundIn = 11, SoundWide = 22, RailIn = 43, RowEnd = 8, RowKey = 30, RowGap = 2, LevelWide = 38, RailGap = 8, LeastRail = 64;

    private void VolumeRow(PlayerRoom room, Rect row)
    {
        double end = row.Right - RowEnd, y = row.Y + (row.Height - RowKey) / 2;
        int keys = (room.List ? 0 : 1) + (room.Output ? 1 : 0);
        double from = row.X + RailIn, to = end - keys * (RowKey + RowGap) - RailGap + RowGap;
        if (room.Volume && to - from < LeastRail)
        {
            Keys(room, new(row.X + RowEnd, row.Y, row.Width - 2 * RowEnd, row.Height), modes: false);
            return;
        }
        if (!room.List)
        {
            this[PlayerPart.Queue] = new(end - RowKey, y, RowKey, RowKey);
            end -= RowKey + RowGap;
        }
        if (room.Output) this[PlayerPart.Output] = new(end - RowKey, y, RowKey, RowKey);
        if (!room.Volume) return;
        this[PlayerPart.Sound] = new(row.X + SoundIn, row.Y, SoundWide, row.Height);
        if (to - LevelWide - RailGap - from >= LeastRail)
        {
            this[PlayerPart.Level] = new(to - LevelWide, row.Y, LevelWide, row.Height);
            to -= LevelWide + RailGap;
        }
        this[PlayerPart.Slider] = new(from, row.Y, to - from, row.Height);
    }

    private const double KeyWide = 44, SliderGap = 6;

    /// What there is to press where the volume has no row of its own, each in the middle of its even share; its key gives the
    /// row to the rail.
    private void Keys(PlayerRoom room, Rect row, bool modes)
    {
        if (room is { Loud: true, Volume: true })
        {
            double key = Math.Min(KeyWide, row.Width / 4), level = Math.Min(LevelWide, row.Width / 4);
            this[PlayerPart.Volume] = new(row.X, row.Y, key, row.Height);
            this[PlayerPart.Slider] = new(row.X + key + SliderGap, row.Y, row.Width - key - level - 2 * SliderGap, row.Height);
            this[PlayerPart.Level] = new(row.Right - level, row.Y, level, row.Height);
            return;
        }
        ReadOnlySpan<(PlayerPart part, bool on)> all =
            [(PlayerPart.Shuffle, modes && room.Shuffle), (PlayerPart.Volume, room.Volume), (PlayerPart.Output, room.Output), (PlayerPart.Queue, !room.List), (PlayerPart.Repeat, modes && room.Repeat)];
        int count = 0;
        foreach (var (_, on) in all)
            if (on) count++;
        if (count == 0) return;
        double share = row.Width / count, size = Math.Min(share, KeyWide);
        int at = 0;
        foreach (var (part, on) in all)
            if (on) this[part] = new(row.X + share * at++ + (share - size) / 2, row.Y, size, row.Height);
    }

    // ── the cover beside the words ──────────────────────────────────────────────────────────────
    private const double LyingIn = 8, LyingGap = 14, LyingCover = 200, LyingPart = 0.42, LyingWords = 128;
    private const double LyingTitle = 20, LyingArtist = 18, LyingPlay = 32, LyingKey = 28, LyingStep = 4, LyingRail = 14, LyingKeys = 30;

    private void Lying(PlayerRoom room, Rect sheet)
    {
        (TitleSize, ArtistSize) = (14, 12);
        double high = sheet.Height - 2 * LyingIn, left = sheet.X + LyingIn + LyingStep, right = sheet.Right - LyingIn - LyingStep;
        double cover = Even(Math.Min(Math.Min(high, sheet.Width * LyingPart), LyingCover));
        if (right - sheet.X - LyingIn - cover - LyingGap >= LyingWords)
        {
            this[PlayerPart.Art] = Square(sheet.X + LyingIn + cover / 2, sheet.Y + sheet.Height / 2, cover);
            left = sheet.X + LyingIn + cover + LyingGap;
        }

        // the song, what plays it and its rail always; then the artist, the other keys, and the times beside the rail
        double wide = right - left, free = high - LyingTitle - LyingPlay - LyingRail;
        bool Take(bool wanted, double more)
        {
            if (!wanted || free < more) return false;
            free -= more;
            return true;
        }
        bool find = room.Find.Width > 0, second = Take(room.Artist || room.Note.Height > 0, LyingArtist), keys = Take(true, LyingKeys + LyingStep);
        bool times = Take(room.Time && !find, SeekBar.High - LyingRail);
        double y = sheet.Y + LyingIn + Math.Floor(free / 2);
        this[PlayerPart.Title] = new(left, y, wide, LyingTitle);
        y += LyingTitle;
        if (second)
        {
            this[room.Note.Height > 0 ? PlayerPart.Note : PlayerPart.Artist] = new(left, y, wide, LyingArtist);
            y += LyingArtist;
        }

        double mid = y + LyingPlay / 2, x = left, end = right;
        if (find)
        {
            this[PlayerPart.Play] = Square(x + LyingPlay / 2, mid, LyingPlay);
            x += LyingPlay + 2 * LyingStep;
            double words = Math.Min(room.Find.Width, right - x), tall = Math.Min(room.Find.Height, LyingPlay);
            this[PlayerPart.Find] = new(x, mid - tall / 2, words, tall);
            x += words + LyingStep;
        }
        else
        {
            this[PlayerPart.Previous] = Square(x + LyingKey / 2, mid, LyingKey);
            x += LyingKey + LyingStep;
            this[PlayerPart.Play] = Square(x + LyingPlay / 2, mid, LyingPlay);
            x += LyingPlay + LyingStep;
            this[PlayerPart.Next] = Square(x + LyingKey / 2, mid, LyingKey);
            x += LyingKey + LyingStep;
        }
        if (!keys && !room.List && end - x >= LyingKey)
        {
            this[PlayerPart.Queue] = Square(end - LyingKey / 2, mid, LyingKey);
            end -= LyingKey + LyingStep;
        }
        if (room.Time && !times && !find && end - x >= LeastTime) this[PlayerPart.Time] = new(x, mid - TimeHigh / 2, end - x, TimeHigh);
        y += LyingPlay;
        if (times)
        {
            SeekLine(room, left, right, y);
            y += SeekBar.High;
        }
        else
        {
            if (!find) this[PlayerPart.Bar] = new(left, y, wide, LyingRail);
            y += LyingRail;
        }
        if (keys) Keys(room, new(left, y + LyingStep, Math.Min(wide, MostWide), LyingKeys), modes: true);
    }

    /// "1:14 / 3:32".
    private const double LeastTime = 70;

    // ── the queue's screen ──────────────────────────────────────────────────────────────────────
    /// From this height on it has the song's own sheet over the lists, and from this size on beside them.
    private const double RoomyFrom = 410, PairWide = 560, PairHigh = 300;

    /// The sheet's part of the width there, and from it to the lists.
    private const double PairLeast = 280, PairMost = 460, PairGap = 14;

    /// In the launcher: from the sheet to the lists, where they begin, and how far the app's name lies in the sheet and the
    /// most of its width.
    private const double HostedGap = 20, HostedTop = 14, HostedIn = 14, HostedSource = 160;

    private static bool Paired(PlayerRoom room) => room is { Wide: >= PairWide, High: >= PairHigh };

    private static Rect PairSheet(PlayerRoom room)
    {
        double half = Math.Floor(room.Wide / 2) - PairGap;
        return room.Hosted ? new(Edge, Edge, half, room.High - 2 * Edge) : new(SheetEdge, SheetTop, Math.Clamp(half, PairLeast, PairMost), room.High - SheetTop - SheetEdge);
    }

    private static double PairLists(PlayerRoom room) => PairSheet(room).Right + (room.Hosted ? HostedGap : PairGap);

    private void Pair(PlayerRoom room)
    {
        var sheet = PairSheet(room);
        Song(room, sheet);
        if (room.Hosted) SourceOn(room, sheet);
        Lists(room, PairLists(room), room.Hosted ? HostedTop : sheet.Y, foot: true, sound: false);
    }

    /// The app's name in the sheet's corner, for want of a top line; the song goes under it where it would lie on it.
    private void SourceOn(PlayerRoom room, Rect sheet)
    {
        if (room.Source.Width <= 0) return;
        var at = new Rect(sheet.X + HostedIn, sheet.Y + HostedIn, Math.Min(room.Source.Width, HostedSource), Small);
        if (Array.Exists(places, place => place is { } one && one != sheet && one.IntersectsWith(at)))
        {
            Array.Clear(places);
            const double down = HostedIn + Small - LyingIn; // LyingIn: the least there is over a song on its sheet
            Song(room, new(sheet.X, sheet.Y + down, sheet.Width, sheet.Height - down));
            this[PlayerPart.Sheet] = sheet;
        }
        this[PlayerPart.Source] = at;
    }

    /// On the sheet over the lists: its own edge, the cover, and between that and the words.
    private const double NowIn = 10, Now = 48, NowTitle = 22, NowArtist = 18, NowGap = 6, NowPlay = 36, SeekGap = 10;

    /// Under the sheet, round the lists' names, and round the hairline over the foot.
    private const double TabGap = 8, ListGap = 8, FootGap = 5, CountHigh = 30;

    private void Listed(PlayerRoom room)
    {
        (TitleSize, ArtistSize) = (15, TextSize.Aside);
        double x = SheetEdge + NowIn, right = room.Wide - x, y = SheetTop + NowIn, words = x + Now + Edge;
        this[PlayerPart.Art] = new(x, y, Now, Now);
        double high = room.Artist ? NowTitle + NowArtist : NowTitle, at = y + (Now - high) / 2;
        this[PlayerPart.Title] = new(words, at, Math.Max(0, right - words), NowTitle);
        if (room.Artist) this[PlayerPart.Artist] = new(words, at + NowTitle, Math.Max(0, right - words), NowArtist);
        y += Now + NowGap;
        if (room.Note.Height > 0)
        {
            this[PlayerPart.Note] = new(x, y, right - x, room.Note.Height);
            y += room.Note.Height + NoteGap;
        }
        Transport(room, room.Wide / 2, y + NowPlay / 2, room.Wide / 2 - x + 2, NowPlay);
        y += NowPlay + RowGap;
        SeekLine(room, x + RowGap, right - RowGap, y);
        y += SeekBar.High + SheetEdge;
        this[PlayerPart.Sheet] = new(SheetEdge, SheetTop, room.Wide - 2 * SheetEdge, y - SheetTop);
        Lists(room, Edge, y + TabGap + RowGap, foot: true, sound: true);
    }

    /// The rail with the times at its ends.
    private void SeekLine(PlayerRoom room, double left, double right, double y)
    {
        if (room.Time)
        {
            Times(room, left, right, y + (SeekBar.High - TimeHigh) / 2);
            left += room.Clock.Width + SeekGap;
            right -= room.Left.Width + SeekGap;
        }
        this[PlayerPart.Bar] = new(left, y, Math.Max(0, right - left), SeekBar.High);
    }

    /// The list goes on so far into the window's edge, for its scroll bar beside the rows.
    public const double ScrollSide = Edge - 1;

    /// How wide the lists' names are together: the lists' whole width, but for the key that empties the queue where it has no
    /// place under them.
    public static double TabsRoom(PlayerRoom room)
    {
        double left = Paired(room) ? PairLists(room) : Edge;
        return Math.Max(0, room.Wide - Edge - left - (room.Clear && !HasFoot(room) ? Small + TopGap : 0));
    }

    private static bool HasFoot(PlayerRoom room) => Paired(room) || room.High >= LowFootFrom;

    /// The lists' names, the list and, under a hairline, how much is in it; `sound`: and how loud and out of what it comes.
    private void Lists(PlayerRoom room, double left, double y, bool foot, bool sound)
    {
        double right = room.Wide - Edge, bottom = room.High - SheetEdge;
        this[PlayerPart.Tabs] = new(left, y, TabsRoom(room), room.Tabs.Height);
        if (!foot && room.Clear) this[PlayerPart.Clear] = new(right - Small, y + (room.Tabs.Height - Small) / 2, Small, Small);
        y += Math.Max(room.Tabs.Height, foot ? 0 : Small) + ListGap;
        if (sound && (room.Volume || room.Output))
        {
            bottom -= FootHigh;
            double from = left, end = right;
            if (room.Output)
            {
                double device = Math.Min(room.Device.Width, room.Volume ? (right - left) * DevicePart : right - left);
                this[PlayerPart.Device] = new(end - device, bottom, device, FootHigh);
                end -= device + Edge;
            }
            if (room.Volume)
            {
                this[PlayerPart.Sound] = new(from, bottom, SoundWide, FootHigh);
                from += SoundWide + SeekGap;
                this[PlayerPart.Slider] = new(from, bottom, Math.Max(0, end - from), FootHigh);
            }
        }
        if (foot && (room.Clear || room.Count.Width > 0))
        {
            bottom -= CountHigh;
            if (room.Clear) this[PlayerPart.Clear] = new(right - CountHigh, bottom, CountHigh, CountHigh);
            if (room.Count.Width > 0) this[PlayerPart.Count] = new(left + RowGap, bottom + (CountHigh - room.Count.Height) / 2, Math.Min(room.Count.Width, right - CountHigh - left - RowGap), room.Count.Height);
        }
        if (foot)
        {
            bottom -= FootGap + 1;
            this[PlayerPart.Rule] = new(left, bottom, right - left, 1);
            bottom -= FootGap;
        }
        this[PlayerPart.List] = new(left, y, right - left + ScrollSide, Math.Max(0, bottom - y));
    }

    private const double DevicePart = 0.46;

    /// In a low window: the cover, the song and the keys on one line, and below that only what still has room.
    private const double LowNow = 44, LowCover = 40, LowPlay = 36, LowSkip = 32, LowGap = 4, LowCoverFrom = 270, LowSoundFrom = 330, LowFootFrom = 270, LowSeekFrom = 250, LowNowFrom = 190, LeastTitle = 40;

    private void ListedLow(PlayerRoom room)
    {
        (TitleSize, ArtistSize) = (14, 12);
        double y = Top + LowGap;
        if (room.High >= LowNowFrom)
        {
            double left = Edge + LowGap, end = room.Wide - Edge, mid = y + LowNow / 2, keys = LowPlay + 2 * (LowSkip + LowGap);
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
                SeekLine(room, Edge + LowGap, room.Wide - Edge - LowGap, y);
                y += SeekBar.High + LowGap;
            }
        }
        Lists(room, Edge, y, foot: HasFoot(room), sound: room.High >= LowSoundFrom);
    }
}
