using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using Bloom.App;
using Bloom.Music;
using Bloom.Search;

namespace Bloom.Ui;

/// 미니 플레이어: the song that is on, on a sheet of its own: its cover, title and artist, a thin rail with its position, the
/// keys that steer it and the volume. The 대기열 key opens the other screen: the queue, Bloom's 재생목록 or 다른 앱 under the same
/// song and keys, or beside them in a wide window (direct; another player keeps its own).
/// When Bloom itself plays nothing, it shows what another app plays (Spotify, a browser: OtherApps) and its buttons steer that
/// app. A view of MusicPlayer: closing it leaves the music on.
internal sealed partial class PlayerTool : IWholeTool
{
    /// The song's screen with everything it is drawn for.
    private static readonly Size SongSize = new(312, 418);

    /// What the next ToolPlace keeps where the queue was open.
    private const string ListState = "list";

    /// Between a chip's ends and its words, and between a sign and the words after it.
    private const double ChipPad = 11, SignGap = 7;

    /// How large the play key's sign is in it, and the note in the place of a cover.
    private const double PlaySign = 0.39, NoCover = 0.24;

    /// How far the play key's fill goes toward the ground under the pointer.
    private const double PlayOver = 0.12;

    /// A cover larger than this has the corner of a card's part, not of an icon.
    private const double IconMost = 56;

    /// The most the words take that say there is no song.
    private const double NoSong = 15;

    private static readonly Palette Ink = PlayerInk.P;

    private readonly Action? findMusic;
    private readonly bool hosted; // in the launcher (PlayerRoom.Hosted)
    private readonly PlayerBoard board;
    private readonly TextBlock source, title, artist, note, time, clock, left, queueTitle, count, level, sound, device, deviceGlyph;
    private readonly SeekBar progress;
    private readonly LevelRail volume = new(accent: true, Ink) { Value = MusicPlayer.Volume };
    private readonly SmoothBorder playButton, art;
    private readonly GlyphKey previousButton, nextButton, clearButton, shuffleButton, repeatButton, volumeButton, outputButton;
    private readonly InvokeBorder toApp, deviceChip;
    private readonly PlayMark playMark = new();
    private readonly TextBlock artGlyph;

    /// Another app's song on top (Bloom plays nothing: NowPlaying.Shown), or null: Bloom's own.
    private MediaNow? shown;

    /// What the cover shows now (set once per change).
    private ImageSource? cover;
    private bool coverSet;

    /// The queue's screen is open, not the song's alone; the volume has the place of the keys (PlayerRoom.Loud).
    private bool listed, loud;

    public string Key => "player";
    public string Name => Tr("미니 플레이어", "Mini Player");
    public char Glyph => PlayerGlyph.Music;
    public FrameworkElement View => board;
    public FrameworkElement? Head => null;
    public string? State => listed ? ListState : null;
    public Size Opens => SongSize;
    public Size Least => PlayerPlan.Least;
    public double? High => listed ? null : SongSize.Height;
    public double? OpenHeight => listed ? PlayerPlan.ListHigh : null;
    public Action? Grow { private get; set; }

    public FrameworkElement WindowButtons
    {
        set => board[PlayerPart.Window] = value;
    }

    public PlayerTool(Action? findMusic = null, string? state = null, bool hosted = false)
    {
        this.findMusic = findMusic;
        this.hosted = hosted;
        listed = state == ListState;

        // ── the song ──
        artGlyph = Theme.Glyph(PlayerGlyph.Music, 20, Ink.TextDim);
        artGlyph.HorizontalAlignment = HorizontalAlignment.Center;
        art = new SmoothBorder { Background = Ink.Tile, Child = artGlyph };
        art.Role = () => art.ActualWidth > IconMost ? Radii.Raised : Radii.App(art.ActualWidth);
        title = Theme.T("", 15, Ink.Text, Theme.Medium);
        artist = Theme.T("", TextSize.Aside, Ink.TextFaint);
        note = Theme.T("", TextSize.Aside, Ink.Text);
        note.TextWrapping = TextWrapping.Wrap;
        note.MaxHeight = 3 * Math.Ceiling(note.FontSize * note.FontFamily.LineSpacing);
        (time, clock, left) = (Figures(), Figures(), Figures());
        left.TextAlignment = TextAlignment.Right;
        progress = new SeekBar(Ink) { Says = () => time.Text };
        AutomationProperties.SetName(progress, Tr("재생 위치", "Playback position"));
        progress.Chosen += SeekTo;

        // ── where it plays ──
        source = Theme.Label("", TextSize.Aside, Ink.Text, Theme.Medium, ellipsis: true, inBorder: true);
        toApp = Chip(source, PlayerPlan.Small, GoToApp);
        toApp.IsEnabled = false;
        WindowChrome.SetIsHitTestVisibleInChrome(toApp, true);
        // the pointer is heard here: a button that is off hears nothing
        var sourceLine = new Border { Background = Brushes.Transparent, Child = toApp };
        sourceLine.MouseEnter += (_, _) => FindAppWindow();

        // ── the keys ──
        var play = new InvokeBorder(TogglePlay)
        {
            Child = playMark,
            ToolTip = Tr("재생 또는 일시정지 (Space)", "Play or pause (Space)"),
        };
        play.Role = () => Radii.Seat(play.ActualWidth > 0 ? play.ActualWidth : GlassFrame.WholeButtonSize);
        play.Look = _ => PaintPlay(play.IsMouseOver);
        ButtonPress.On(play, PaintPlay, look: Ink);
        play.TakePointer();
        play.TakeKeyboard();

        void PaintPlay(bool over)
        {
            bool lit = Ink.ContrastTheme;
            play.Background = lit ? Ink.Main : over ? Toward(Ink.Text.Color, Ink.Solid.Color, PlayOver) : Ink.Text;
            playMark.Ink = lit ? Ink.MainInk : Ink.Solid;
        }
        playButton = play;
        previousButton = new(PlayerGlyph.Previous, Tr("이전 곡 (3초 넘게 들었으면 처음부터)", "Previous Track (restarts track if past 3s)"), Previous, Ink);
        nextButton = new(PlayerGlyph.Next, Tr("다음 곡", "Next Track"), Next, Ink);
        shuffleButton = SheetKey(PlayerGlyph.Shuffle, "", ToggleShuffle);
        repeatButton = SheetKey(PlayerGlyph.RepeatAll, "", CycleRepeat);
        volumeButton = SheetKey(PlayerGlyph.Volume, Tr("볼륨", "Volume"), () => Louder(!loud));
        outputButton = SheetKey(PcGlyphs.Speaker, Tr("소리 출력 장치", "Audio Output Device"), () => ChooseOutput(outputButton!));
        var back = new GlyphKey(G.Back, Tr("뒤로", "Back"), () => ShowList(false), Ink, 12, seated: true);
        WindowChrome.SetIsHitTestVisibleInChrome(back, true);

        // ── the volume ──
        _ = new VolumeLevel(volume, SetVolume, _ => { });
        volume.TakeKeyboard();
        volume.PreviewKeyDown += VolumeKey;
        level = Figures();
        level.TextAlignment = TextAlignment.Right;
        sound = Theme.Glyph(PlayerGlyph.Volume, 15, Ink.TextDim);
        sound.HorizontalAlignment = HorizontalAlignment.Center;

        // ── what it comes out of ──
        deviceGlyph = Theme.Glyph(PcGlyphs.Speaker, 13, Ink.Text);
        deviceGlyph.Margin = new Thickness(0, 0, SignGap, 0);
        device = Theme.Label("", TextSize.Aside, Ink.Text, Theme.Medium, ellipsis: true, inBorder: true);
        deviceChip = Chip(new DockPanel { Children = { deviceGlyph, device } }, PlayerPlan.FootHigh, () => ChooseOutput(deviceChip!));
        deviceChip.ToolTip = Tr("소리 출력 장치", "Audio Output Device");
        // the device picked in it is told of only after it closed
        outputs.Closed += () => View.Dispatcher.BeginInvoke(Listen, DispatcherPriority.Background);

        // ── the lists ──
        var beside = new Thickness(0, 0, PlayerPlan.ScrollSide, 0);
        list = new(beside, SongRow);
        scroll = ToolUi.Scroll(shelf);
        scroll.Padding = beside;
        queueTitle = Theme.T("", 13, Ink.Text, Theme.Medium);
        queueTitle.Margin = new Thickness(2, 0, 0, 0);
        tabs = new Segmented(new[] { ("queue", Tr("대기열", "Queue")), ("lists", Tr("재생목록", "Playlists")), ("apps", Tr("다른 앱", "Other Apps")) }, "queue");
        tabs.Fill();
        tabs.TakeKeyboard(arrows: true);
        tabs.Picked += _ => ShowTab();
        count = Theme.T("", 12, Ink.TextFaint, null, false);
        clearButton = new(G.Delete, Tr("대기열 비우기 (지금 곡은 유지)", "Clear Queue (keeps current track)"), MusicPlayer.ClearRest, Ink, 13);
        (saveField, saveBox, shelfNote) = Shelf();

        board = new PlayerBoard
        {
            Own = SongSize,
            Dress = Dress,
            Focusable = true,
            [PlayerPart.Sheet] = new PlayerGround(Ink),
            [PlayerPart.Rule] = new Border { Background = Ink.Rule, IsHitTestVisible = false },
            [PlayerPart.Art] = art,
            [PlayerPart.Play] = play,
            [PlayerPart.Previous] = previousButton,
            [PlayerPart.Next] = nextButton,
            [PlayerPart.Back] = back,
            [PlayerPart.Source] = sourceLine,
            [PlayerPart.Title] = title,
            [PlayerPart.Artist] = artist,
            [PlayerPart.Time] = time,
            [PlayerPart.Note] = note,
            [PlayerPart.Find] = Find(),
            [PlayerPart.Shuffle] = shuffleButton,
            [PlayerPart.Queue] = SheetKey(PlayerGlyph.List, Tr("대기열", "Queue"), () => ShowList(true)),
            [PlayerPart.Volume] = volumeButton,
            [PlayerPart.Output] = outputButton,
            [PlayerPart.Repeat] = repeatButton,
            [PlayerPart.Slider] = volume,
            [PlayerPart.Level] = level,
            [PlayerPart.Bar] = progress,
            [PlayerPart.Clock] = clock,
            [PlayerPart.Left] = left,
            [PlayerPart.Tabs] = new Grid { Children = { queueTitle, new FittedTabs { Child = tabs } } },
            [PlayerPart.Count] = count,
            [PlayerPart.Clear] = clearButton,
            [PlayerPart.List] = new Grid { Children = { list, scroll } },
            [PlayerPart.Sound] = sound,
            [PlayerPart.Device] = deviceChip,
        };

        View.PreviewKeyDown += (_, e) => PlayKey(e, Keyboard.Modifiers, TogglePlay);
        View.MouseDown += (_, _) => View.Focus();
        window = new MinimizedWatch(View, Follow);
        View.IsVisibleChanged += OnVisible;
        NowPlaying.ArtCame += OwnArtCame;
        UiStyle.Changed += RestyleRows;
        Theme.Changed += Recolour;
        pc.Changed += ShowOutput;
        InkThumbs();
        ShowOutput();
        Refresh();
    }

    /// A key on the sheet, bare until something of it is on.
    private static GlyphKey SheetKey(char glyph, string tip, Action click) => new(glyph, tip, click, Ink, 15);

    private static SolidColorBrush Toward(Color from, Color to, double part)
    {
        byte Of(byte a, byte b) => (byte)Math.Round(a + (b - a) * part);
        return new(Color.FromRgb(Of(from.R, to.R), Of(from.G, to.G), Of(from.B, to.B)));
    }

    /// What goes by the theme and not by a brush of it: the contrast theme has other brushes for the same parts.
    private void Recolour()
    {
        InkThumbs();
        progress.Ink();
        playButton.Restyle();
    }

    /// Words, or a sign with words, on a plate of their own that takes a press.
    private static InvokeBorder Chip(FrameworkElement words, double high, Action click)
    {
        var chip = new InvokeBorder(click) { Child = words, Padding = new Thickness(ChipPad, 0, ChipPad, 0), Role = () => Radii.Control(high) };
        ButtonLook.Apply(chip, Ink);
        chip.TakePointer();
        chip.TakeKeyboard();
        return chip;
    }

    /// A time or a number, whose figures keep their places as they change.
    private static TextBlock Figures()
    {
        var words = Theme.Label("", 12, Ink.TextFaint);
        Typography.SetNumeralAlignment(words, FontNumeralAlignment.Tabular);
        return words;
    }

    /// The words as large as the plan has room for, and the play sign as large as its key.
    private void Dress(PlayerPlan plan)
    {
        (title.FontSize, artist.FontSize) = (songOn ? plan.TitleSize : Math.Min(NoSong, plan.TitleSize), plan.ArtistSize);
        title.TextAlignment = artist.TextAlignment = note.TextAlignment = time.TextAlignment = plan.Middle ? TextAlignment.Center : TextAlignment.Left;
        if (plan[PlayerPart.Play] is { } play) playMark.Side = 2 * Math.Round(play.Width * PlaySign / 2);
        if (plan[PlayerPart.Bar] is { } bar) progress.Height = bar.Height;
        if (plan[PlayerPart.Art] is { } picture) artGlyph.FontSize = Math.Clamp(Math.Round(picture.Width * NoCover), 14, 40);
    }

    // ── watching ────────────────────────────────────────────────────────────────────────────────
    private readonly MinimizedWatch window;
    private bool watching;
    private DateTime watchedAt;

    private void OnVisible(object sender, DependencyPropertyChangedEventArgs e) => Follow();

    private void Follow()
    {
        Watch(View.IsVisible && !window.Minimized);
        Listen();
    }

    /// The player is asked how it stands only while the tool is on screen (an attached tool hides with the launcher):
    /// MusicPlayer's half-second changes, and its questions to the other apps, stop with the last view that watches.
    private void Watch(bool on)
    {
        if (on == watching) return;
        watching = on;
        if (!on)
        {
            MusicPlayer.Changed -= Refresh;
            MusicPlayer.Watch(false);
            return;
        }
        watchedAt = HomePlayer.WatchStart(MusicPlayer.Watched, DateTime.UtcNow);
        soughtFor = null; // windows came and went meanwhile
        MusicPlayer.Changed += Refresh;
        MusicPlayer.Watch(true);
        Refresh();
    }

    /// Windows' sessions and their pictures were let go when the last view stopped watching, and come back a moment after
    /// this one watches again: for that long (the home's rule and time, HomePlayer.StandsIn) what was drawn of the other
    /// apps stands, so a tool that shows again does not flash "nothing playing" and empty covers.
    private bool Settling => HomePlayer.StandsIn(false, MusicPlayer.External, true, watching, DateTime.UtcNow - watchedAt);

    // ── the two screens ─────────────────────────────────────────────────────────────────────────
    /// The queue's screen, for which a window of its own grows and which it gives back after, or the song's.
    private void ShowList(bool on)
    {
        if (on == listed) return;
        (listed, loud) = (on, false);
        Refresh();
        Grow?.Invoke();
        Listen();
        View.Focus();
    }

    /// The volume in the place of the keys, or those again.
    private void Louder(bool on)
    {
        loud = on;
        Refresh();
        if (loud) View.Dispatcher.BeginInvoke(() => volume.Focus(), DispatcherPriority.Input);
    }

    public bool TakesKey(Key key)
    {
        if (outputs.HandleKey(key)) return true;
        if (!loud || board.Plan?[PlayerPart.Volume] is null || key != System.Windows.Input.Key.Escape) return false;
        Louder(false);
        return true;
    }

    // ── what the sound comes out of ─────────────────────────────────────────────────────────────
    private readonly PcState pc = PcState.Now;
    private readonly PopupMenu outputs = new();
    private FrameworkElement? askedFrom;
    private IDisposable? hearing;

    /// The PC's devices are read and listened to only while one is named here or picked.
    private void Listen()
    {
        bool on = (watching && listed) || outputs.IsOpen;
        if (on == hearing is not null) return;
        var was = hearing;
        hearing = on ? pc.Want(PcWant.Sound) : null;
        was?.Dispose();
    }

    private void ShowOutput()
    {
        var now = pc.DefaultOutput;
        char sign = now is null ? PcGlyphs.Speaker : PcGlyphs.Of(now);
        device.Text = now?.Name ?? Tr("소리 출력 장치", "Audio Output Device");
        deviceGlyph.Text = sign.ToString();
        outputButton.Sign = sign;
        if (outputs.IsOpen) OpenOutputs(); // they came, or another one is on
    }

    private void ChooseOutput(FrameworkElement from)
    {
        askedFrom = from;
        OpenOutputs();
        Listen();
    }

    /// The devices, or while none is known the way to Windows' own list of them.
    private void OpenOutputs()
    {
        var actions = Engine.OutputActions(pc);
        if (actions.Count == 0) actions.Add(new() { Title = Tr("소리 설정", "Sound settings"), Glyph = G.Settings, Run = () => pc.OpenSettings(WindowsPage.Sound) });
        outputs.Open(actions, askedFrom, Tr("소리 출력 장치", "Audio Output Device"));
    }

    // ── the volume ──────────────────────────────────────────────────────────────────────────────
    private void SetVolume(int to)
    {
        if (!MusicPlayer.External && shown is null) MusicPlayer.Volume = to;
        ShowVolume();
    }

    private void ShowVolume()
    {
        int now = MusicPlayer.Volume;
        char sign = now == 0 ? PlayerGlyph.Mute : PlayerGlyph.Volume;
        volume.Value = now;
        volume.ToolTip = Tr($"볼륨 {now}", $"Volume {now}");
        level.Text = VolumeLevel.Words(now) + "%";
        volumeButton.Sign = sign;
        sound.Text = sign.ToString();
    }

    /// By one with each arrow, finer than a slider's own step.
    private void VolumeKey(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.None || volume.IsMouseCaptured) return;
        int by = e.Key switch { System.Windows.Input.Key.Left or System.Windows.Input.Key.Down => -1, System.Windows.Input.Key.Right or System.Windows.Input.Key.Up => 1, _ => 0 };
        if (by == 0) return;
        SetVolume(Math.Clamp(MusicPlayer.Volume + by, 0, 100));
        e.Handled = true;
    }

    // ── the song ────────────────────────────────────────────────────────────────────────────────
    /// Everything the view shows, from the player (or from another app when Bloom plays nothing).
    private void Refresh()
    {
        var now = NowPlaying.Shown;
        // another app's song was on top and the sessions are not back yet: it stays as drawn (Settling)
        if (now is null && shown is not null && OtherApps.Sessions.Count == 0 && !MusicPlayer.IsPlaying && !MusicPlayer.IsPaused && Settling) return;
        shown = now;
        if (shown is { } other) ShowOther(other);
        else ShowOwn();
        ShowArt();
        ShowVolume();
        ShowLists();

        bool own = !MusicPlayer.External && shown is null;
        volumeButton.Lit = loud && own;
        static Size There(bool there) => there ? PlayerRoom.There : default;
        board.Room = new PlayerRoom
        {
            List = listed,
            Hosted = hosted,
            Loud = loud,
            Source = There(source.Text.Length > 0),
            Artist = artist.Text.Length > 0,
            Time = time.Text.Length > 0,
            Shuffle = shuffles,
            Repeat = repeats,
            Volume = own,
            Output = true,
            Clear = !MusicPlayer.External && tabs.Value == "queue" && MusicPlayer.Queue.Items.Count > 0,
            Note = There(note.Text.Length > 0),
            Count = There(count.Text.Length > 0),
            Find = There(own && !MusicPlayer.HasSong && !listed && findMusic is not null),
        };
    }

    /// Bloom's own song (or the other player's the settings chose).
    private void ShowOwn()
    {
        bool has = MusicPlayer.HasSong, direct = !MusicPlayer.External;
        source.Text = !direct ? PlayerWays.NameOf(MusicPlayer.Way) : has ? "Bloom" : hosted ? "" : Name; // the launcher's heading says it
        toApp.IsEnabled = false;
        toApp.ToolTip = null;
        title.Text = has ? MusicPlayer.Title : Tr("재생 중인 곡이 없습니다", "Nothing is playing");
        artist.Text = has ? Join(MusicPlayer.Artist, MusicPlayer.Album) : "";
        note.Text = MusicPlayer.Note ?? "";
        (songOn, playMark.Playing) = (has, MusicPlayer.IsPlaying);
        Usable(previousButton, true);
        Usable(playButton, true);
        Usable(nextButton, true);
        Position(has ? MusicPlayer.Position : null, MusicPlayer.Length, MusicPlayer.CanSeek);
        ShowModes(direct, MusicPlayer.Shuffle, MusicPlayer.Repeat);
    }

    /// Another app's song: where it plays, its title, artist and album, its buttons as far as it takes them.
    private void ShowOther(MediaNow other)
    {
        string app = OtherApps.NameOf(other.App);
        bool came = soughtFor != other.App || source.Text != app;
        source.Text = app;
        if (came) FindAppWindow();
        title.Text = other.Title;
        artist.Text = Join(other.Artist, other.Album);
        note.Text = "";
        (songOn, playMark.Playing) = (true, other.Status == MediaStatus.Playing);
        Usable(previousButton, other.CanPrevious);
        Usable(playButton, other.CanToggle);
        Usable(nextButton, other.CanNext);
        var length = other.Length;
        Position(length > TimeSpan.Zero ? OtherApps.PositionOf(other, DateTime.UtcNow) : null, length, other.CanSeek && length > TimeSpan.Zero);
        ShowModes(true, other.CanShuffle ? other.Shuffle : null, other.CanRepeat ? other.Repeat : null);
    }

    /// There is a song, not only words that say there is none.
    private bool songOn;

    /// Where the song is, on its rail and in words: none where the player does not say.
    private void Position(TimeSpan? at, TimeSpan length, bool seeks)
    {
        bool known = at is not null && length > TimeSpan.Zero;
        progress.IsEnabled = seeks;
        progress.Value = known ? at!.Value / length : 0;
        clock.Text = at is { } played ? MusicPlayer.Clock(played) : "";
        left.Text = known ? MusicPlayer.Clock(length) : "";
        time.Text = known ? clock.Text + " / " + left.Text : clock.Text;
    }

    /// The app whose window was looked for last.
    private string? soughtFor;

    /// The app's name goes to the app's window while it has one, and is only words else. Looked for when another app comes on
    /// top and when the pointer comes over it, not with every change.
    private async void FindAppWindow()
    {
        if (shown is not { } other) return;
        soughtFor = other.App;
        var window = AppWindows.OfSession(other.App, await OpenWindows.Refresh());
        if (shown?.App != other.App) return;
        toApp.IsEnabled = window is not null;
        toApp.ToolTip = window is null ? null : Tr("창으로 이동", "Go to window");
        AutomationProperties.SetName(toApp, window is null ? source.Text : $"{source.Text}, {toApp.ToolTip}");
    }

    /// In a browser that is the window used last, whichever tab plays. One closed meanwhile leaves words behind.
    private async void GoToApp()
    {
        if (shown is not { } other) return;
        if (AppWindows.OfSession(other.App, await OpenWindows.Refresh()) is not { } window || Engine.GoTo(window.Handle) == WindowAnswer.Gone) FindAppWindow();
    }

    /// One the app does not take is faded.
    private static void Usable(UIElement button, bool on)
    {
        button.IsEnabled = on;
        button.Opacity = on ? 1 : GlyphKey.Faded;
    }

    private static string Join(string a, string b) => a.Length > 0 && b.Length > 0 ? a + ", " + b : a + b;

    /// Whether 무작위 and 반복 work: not with another player chosen, or an app that does not take them.
    private bool shuffles, repeats;

    /// 무작위 and 반복: lit when on, the tooltip says what a click does.
    private void ShowModes(bool show, bool? shuffle, Repeat? repeat)
    {
        (shuffles, repeats) = (show && shuffle is not null, show && repeat is not null);
        bool on = shuffleButton.Lit = shuffle == true;
        shuffleButton.ToolTip = on ? Tr("무작위 재생 켜짐, 누르면 끕니다", "Shuffle on, click to turn off") : Tr("무작위 재생 꺼짐, 누르면 켭니다", "Shuffle off, click to turn on");
        var r = repeat ?? Repeat.Off;
        repeatButton.Sign = r == Repeat.One ? PlayerGlyph.RepeatOne : PlayerGlyph.RepeatAll;
        repeatButton.Lit = r != Repeat.Off;
        repeatButton.ToolTip = r switch
        {
            Repeat.All => Tr("전체 반복, 누르면 한 곡 반복", "Repeat all, click to repeat one"),
            Repeat.One => Tr("한 곡 반복, 누르면 반복을 끕니다", "Repeat one, click to turn off repeat"),
            _ => Tr("반복 꺼짐, 누르면 전체 반복", "Repeat off, click to repeat all"),
        };
    }

    // ── the buttons: Bloom's own song, or the app's on top ──────────────────────────────────────
    /// One press toggles the current player once. The playlist name, focused buttons and IME switches keep their Space.
    internal static void PlayKey(KeyEventArgs e, ModifierKeys mods, Action toggle)
    {
        if (mods != ModifierKeys.None || e.OriginalSource is TextBox || TutorialParts.TakesEnter(e.OriginalSource) ||
            App.Hotkeys.Pressed(e) != System.Windows.Input.Key.Space) return;
        e.Handled = true;
        if (!e.IsRepeat) toggle();
    }

    private void TogglePlay() => NowPlaying.Press(shown, PlayerOp.Toggle);

    private void Previous() => NowPlaying.Press(shown, PlayerOp.Previous);

    private void Next() => NowPlaying.Press(shown, PlayerOp.Next);

    private void SeekTo(double fraction)
    {
        if (shown is { } other) OtherApps.Seek(other, fraction);
        else MusicPlayer.Seek(fraction);
    }

    private void ToggleShuffle()
    {
        if (shown is { } other) OtherApps.ToggleShuffle(other);
        else MusicPlayer.Shuffle = !MusicPlayer.Shuffle;
    }

    private void CycleRepeat()
    {
        if (shown is { } other) OtherApps.CycleRepeat(other);
        else MusicPlayer.CycleRepeat();
    }

    /// The cover: Bloom's song's (asked for when the song changes: NowPlaying), or the app's on top; a music note on a
    /// plate until it comes or without one.
    private void ShowArt()
    {
        var img = NowPlaying.ArtOf(shown);
        // the same app's same song whose picture is still on its way back (Settling): the cover drawn stays
        if (img is null && !NowPlaying.ArtSettled(shown) && cover is not null && shown is { } o && covered is { } was && was.SessionKey == o.SessionKey && was.Title == o.Title && was.Artist == o.Artist) return;
        covered = shown;
        Cover(img);
    }

    /// The other app's song the cover was last drawn for (null: Bloom's own).
    private MediaNow? covered;

    private void OwnArtCame()
    {
        if (shown is null) Cover(NowPlaying.ArtOf(null));
    }

    private void Cover(ImageSource? img)
    {
        if (coverSet && ReferenceEquals(img, cover)) return;
        cover = img;
        coverSet = true;
        art.Background = img is null ? Ink.Tile : CoverBrush.Of(img);
        artGlyph.Visibility = img is null ? Visibility.Visible : Visibility.Collapsed;
    }

    // ── QA ──────────────────────────────────────────────────────────────────────────────────────
    /// A still frame with no file open and no playback device.
    internal void PositionForQa(TimeSpan at, TimeSpan duration)
    {
        Position(at, duration, true);
        board.Room = board.Room with { Time = true, Find = default };
    }

    /// The same with a cover, and the song as if it were playing.
    internal void SongForQa(ImageSource picture, TimeSpan at, TimeSpan duration)
    {
        Cover(picture);
        playMark.Playing = true;
        PositionForQa(at, duration);
    }

    /// The pointer on the app's name.
    internal void PointAtAppForQa() => toApp.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseEnterEvent });

    /// The queue's screen, and the volume in the place of the keys, as their keys show them.
    internal void ShowListForQa(bool on) => ShowList(on);
    internal void ShowVolumeForQa() => Louder(true);

    public void FocusFirst() => View.Dispatcher.BeginInvoke(() => View.Focus(), DispatcherPriority.Input);

    public void Closed()
    {
        View.IsVisibleChanged -= OnVisible;
        window.Stop();
        Watch(false);
        outputs.Close();
        hearing?.Dispose();
        hearing = null;
        pc.Changed -= ShowOutput;
        NowPlaying.ArtCame -= OwnArtCame;
        UiStyle.Changed -= RestyleRows;
        Theme.Changed -= Recolour;
    }
}
