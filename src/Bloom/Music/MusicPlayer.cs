using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.App;
using Bloom.Core;

namespace Bloom.Music;

/// Segoe Fluent Icons of the player (G has the rest).
internal static class PlayerGlyph
{
    public const char Music = '\uE8D6', Play = '\uE768', Pause = '\uE769', Next = '\uE893', Previous = '\uE892', Volume = '\uE767', Mute = '\uE74F';
    public const char Shuffle = '\uE8B1', RepeatAll = '\uE8EE', RepeatOne = '\uE8ED', List = '\uE8FD';
}

/// 미니 플레이어's player, one for the whole app (the window is only a view of it; closing it leaves the music on) and
/// the one place that plays a file: `Play` and `Enqueue`. Four ways (설정 > 도구 > 미니 플레이어): 직접 — Bloom opens the file
/// itself (WPF MediaPlayer = Media Foundation, read only; the queue is Bloom's own); JRiver — its web service (MCWS);
/// foobar2000 and MusicBee — their command lines, the song and the state read from Windows' media session (foobar2000)
/// or the window's title (MusicBee). A music file is only ever read, by Bloom or by the player. UI thread only.
internal static partial class MusicPlayer
{
    public static readonly PlayQueue Queue = new() { Repeat = RepeatOf(Settings.Current.PlayerRepeat), Shuffle = Settings.Current.PlayerShuffle };

    /// The song, the state or the position changed (also every half second while a view is watching).
    public static event Action? Changed;

    public static string Way => PlayerWays.Of(Settings.Current.PlayerMode);

    public static bool External => PlayerWays.IsExternal(Way);

    // ── direct ──────────────────────────────────────────────────────────────────────────────────
    private static MediaPlayer? media;
    private static bool playing, paused, opened;
    private static TimeSpan length;

    /// Songs in a row that would not open: a queue where none opens stops instead of going round and round (반복).
    /// Counted again from 0 when a song is chosen to play (Play, PlayAll, PlayAt, OpenHanded).
    private static int failedRun;

    // ── another player: its song (null: none), and whether it plays by the commands sent, for one that does not say ──
    private static HttpClient? http;
    private static bool exPlaying;
    /// Goes up with every change of the player or its login: an answer to an older one is dropped.
    private static int playerVersion;
    private static int? polling;
    private static AppSong? ex;
    private static Task<string?>? jrAuth;

    /// A line under the song: why nothing plays, what was skipped.
    public static string? Note { get; private set; }

    /// How the last request reached another player: "media session", "command line" or "MCWS" (QA's log).
    public static string? Via { get; private set; }

    // ── what the view shows ─────────────────────────────────────────────────────────────────────
    public static bool HasSong => External ? ex is not null : Queue.Current is not null;

    public static bool IsPlaying => External ? ex is { Shown.Playing: true } : playing;

    /// Direct: a song is open and paused (it goes on from there).
    public static bool IsPaused => !External && paused;

    public static string Title => (External ? ex?.Shown.Title : Queue.Current?.Title) ?? "";

    public static string Artist => (External ? ex?.Shown.Artist : Queue.Current?.Artist) ?? "";

    public static string Album => External ? "" : Queue.Current?.Album ?? "";

    public static TimeSpan Length => External ? ex?.Shown.Length ?? TimeSpan.Zero : length;

    public static TimeSpan Position
    {
        get
        {
            if (!External) return media is null || !opened ? TimeSpan.Zero : media.Position;
            // MusicBee's window names the song and no time
            return ex is null || (Way == PlayerWays.MusicBee && Length == TimeSpan.Zero) ? TimeSpan.Zero : OtherApps.PositionOf(ex.Shown, DateTime.UtcNow);
        }
    }

    /// Dragging the progress bar works when Bloom plays the file itself.
    public static bool CanSeek => !External && opened && length > TimeSpan.Zero;

    /// The volume is Bloom's own only when it plays (the others have their own).
    public static bool CanVolume => !External;

    public static int Volume
    {
        get => Math.Clamp(Settings.Current.PlayerVolume, 0, 100);
        set
        {
            Settings.Current.PlayerVolume = Math.Clamp(value, 0, 100);
            if (media is not null) media.Volume = Volume / 100.0;
        }
    }

    /// 반복 (direct; the other players have their own): off, the whole queue, the song on. Kept in the settings.
    public static Repeat Repeat
    {
        get => Queue.Repeat;
        set
        {
            Queue.Repeat = value;
            Settings.Current.PlayerRepeat = value.ToString().ToLowerInvariant();
            Settings.Save();
            QueueChanged();
        }
    }

    /// Off → the whole queue → the song on → off.
    public static void CycleRepeat() => Repeat = Repeat switch { Repeat.Off => Repeat.All, Repeat.All => Repeat.One, _ => Repeat.Off };

    public static Repeat RepeatOf(string? setting) => Enum.TryParse(setting, true, out Repeat r) && Enum.IsDefined(r) ? r : Repeat.Off;

    /// 무작위 (direct): the songs after the one on play in a shuffled order. Kept in the settings.
    public static bool Shuffle
    {
        get => Queue.Shuffle;
        set
        {
            Queue.Shuffle = value;
            Settings.Current.PlayerShuffle = value;
            Settings.Save();
            QueueChanged();
        }
    }

    // ── watching (a view is open) ───────────────────────────────────────────────────────────────
    private static DispatcherTimer? timer;
    private static int watchers, ticks;

    /// A view starts or stops watching: while one does, Changed comes every half second, and every second another player
    /// (or, the direct way, the other apps: OtherApps) is asked how it stands.
    public static void Watch(bool on)
    {
        watchers = Math.Max(0, watchers + (on ? 1 : -1));
        if (watchers == 0)
        {
            timer?.Stop();
            OtherApps.Forget();
            return;
        }
        timer ??= new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(500) };
        timer.Tick -= OnTick;
        timer.Tick += OnTick;
        timer.Start();
        Ask();
    }

    public static bool Watched => watchers > 0;

    /// Another app's song changed by a press or its answer (OtherApps): the views are told now, not at the next half second.
    public static void Announce() => Changed?.Invoke();

    private static void OnTick(object? sender, EventArgs e)
    {
        if (++ticks % 2 == 0) Ask();
        Changed?.Invoke();
    }

    private static void Ask()
    {
        if (External) _ = Poll();
        else _ = OtherApps.Poll();
    }

    /// The settings' way of playing changed (or the JRiver address, user or password): what the other way was playing
    /// stops (another player's own music is left alone). An import need not contact a player nobody is watching.
    public static void ModeChanged(bool pollWhenHidden = true)
    {
        StopDirect();
        Note = null;
        ex = null;
        exPlaying = false;
        playerVersion++;
        CancelJriver();
        jrAuth = null;
        OtherApps.Forget();
        if (Watched || pollWhenHidden && External) Ask();
        Changed?.Invoke();
    }

    /// JRiver's address, user or password changed in the settings: it is asked again with them.
    public static void JriverChanged()
    {
        jrAuth = null;
        if (Way != PlayerWays.Jriver) return;
        playerVersion++;
        CancelJriver();
        Note = null;
        _ = Poll();
    }

    // ── actions ─────────────────────────────────────────────────────────────────────────────────
    /// Plays the file now. Direct: it goes in right after the song that is on, the queue around it stays. Another
    /// player: its own "play this file".
    public static void Play(string path) => Play(Track.Of(path));

    public static void Play(Track t)
    {
        if (Reject(t) is { } why)
        {
            Skipped(new List<(Track, string)> { (t, why) }, false);
            return;
        }
        Note = null;
        if (External)
        {
            _ = Run(PlayerOp.Play, t);
            return;
        }
        failedRun = 0;
        Start(Queue.InsertNext(t));
        _ = Tag(new[] { t });
    }

    /// At the end of the queue; when nothing is on (direct) it begins. Another player: its own "add to the queue".
    public static void Enqueue(string path) => Enqueue(Track.Of(path));

    public static void Enqueue(Track t)
    {
        if (Reject(t) is { } why)
        {
            Skipped(new List<(Track, string)> { (t, why) }, false);
            return;
        }
        Note = null;
        if (External)
        {
            _ = Run(PlayerOp.Add, t);
            return;
        }
        Queue.Add(t);
        _ = Tag(new[] { t });
        if (!playing && !paused) Advance(1);
        else QueueChanged();
    }

    /// A playlist's songs in place of the queue: the first (무작위: any) plays. Direct only.
    public static void PlayAll(IReadOnlyList<Track> tracks)
    {
        if (External) return;
        StopDirect();
        Queue.Clear();
        failedRun = 0;
        Note = null;
        foreach (var t in tracks) Queue.Add(t);
        _ = Tag(tracks);
        Advance(1);
    }

    /// A playlist's songs at the end of the queue; when nothing is on they begin. Direct only.
    public static void EnqueueAll(IReadOnlyList<Track> tracks)
    {
        if (External) return;
        Note = null;
        foreach (var t in tracks) Queue.Add(t);
        _ = Tag(tracks);
        if (!playing && !paused) Advance(1);
        else QueueChanged();
    }

    /// A playlist file (.m3u, .m3u8; Explorer's or the search's): its songs in place of the queue, or after it (`add`).
    /// False: the direct way is not on, or the file names no song that is there.
    public static bool OpenPlaylist(string path, bool add = false)
    {
        string why;
        if (External) why = Tr("재생목록은 직접 재생에서만 열 수 있습니다 (설정 > 도구 > 미니 플레이어)", "Playlists can only be opened in Direct Playback mode (Settings > Tools > Mini Player)");
        else if (Playlists.Read(path) is not { Count: > 0 } tracks) why = Tr("재생할 곡이 없는 재생목록", "Playlist has no playable tracks");
        else
        {
            if (add) EnqueueAll(tracks);
            else PlayAll(tracks);
            return true;
        }
        Note = why;
        Notices.Result(false, Tr("미니 플레이어", "Mini Player"), Path.GetFileName(path), why);
        Changed?.Invoke();
        return false;
    }

    /// Explorer starts one Bloom per selected file, a moment apart: a file handed over this soon after the one before
    /// it goes in after that one instead of cutting it off, so a selection plays in turn.
    private static readonly TimeSpan HandedRun = TimeSpan.FromSeconds(2);

    private static DateTime handedAt;

    /// Direct: where the next file of the run goes in the queue.
    private static int handedNext;

    /// A file Explorer handed over (연결 프로그램 > Bloom): plays now, or goes in after the one handed over just before
    /// it (another player: at the end of its queue).
    public static void OpenHanded(string path)
    {
        var now = DateTime.UtcNow;
        bool following = now - handedAt < HandedRun;
        handedAt = now;
        if (!following || External)
        {
            if (following) Enqueue(path);
            else Play(path);
            handedNext = Queue.Index + 1;
            return;
        }
        var t = Track.Of(path);
        if (Reject(t) is { } why)
        {
            Skipped(new List<(Track, string)> { (t, why) }, false);
            return;
        }
        int at = Queue.Insert(handedNext, t, true);
        handedNext = at + 1;
        _ = Tag(new[] { t });
        if (!playing && !paused)
        {
            failedRun = 0;
            Start(at); // the first was not played
        }
        else QueueChanged();
    }

    public static void Toggle()
    {
        if (External)
        {
            _ = Run(PlayerOp.Toggle, null);
            return;
        }
        if (media is not null && playing)
        {
            media.Pause();
            playing = false;
            paused = true;
        }
        else if (media is not null && paused)
        {
            media.Play();
            playing = true;
            paused = false;
        }
        else if (Queue.Current is not null) Start(Queue.Index); // it ended: again
        else if (Queue.Items.Count > 0) Advance(1);
        if (opened) Session?.Playback();
        Changed?.Invoke();
    }

    public static void Next()
    {
        if (External) _ = Run(PlayerOp.Next, null);
        else Advance(1);
    }

    /// The song before; more than 3 seconds into this one (or nothing before), this one from its start.
    public static void Previous()
    {
        if (External)
        {
            _ = Run(PlayerOp.Previous, null);
            return;
        }
        if (Position > TimeSpan.FromSeconds(3))
        {
            Seek(0);
            return;
        }
        Advance(-1); // none before: this one from its start
    }

    /// Stops playing (direct: Bloom's own; another player: its stop button).
    public static void Stop()
    {
        if (External)
        {
            _ = Run(PlayerOp.Stop, null);
            return;
        }
        StopDirect();
        Changed?.Invoke();
    }

    /// Direct: to a place in the song, 0 … 1.
    public static void Seek(double fraction)
    {
        if (media is null || !opened) return;
        var position = length > TimeSpan.Zero ? TimeSpan.FromTicks((long)(length.Ticks * Math.Clamp(fraction, 0, 1))) : TimeSpan.Zero;
        media.Position = position;
        Session?.Playback(position);
        Changed?.Invoke();
    }

    /// Direct: the song at that place of the queue.
    public static void PlayAt(int i)
    {
        if (External || i < 0 || i >= Queue.Items.Count) return;
        if (Reject(Queue.Items[i]) is { } why)
        {
            Skipped(new List<(Track, string)> { (Queue.Items[i], why) }, false);
            return;
        }
        failedRun = 0;
        Start(i);
    }

    public static void Remove(int i)
    {
        if (Queue.RemoveAt(i)) QueueChanged();
    }

    /// Everything but the song that is on.
    public static void ClearRest()
    {
        if (Queue.Current is { } now)
        {
            Queue.Clear();
            Queue.Add(now);
            Queue.Index = 0;
        }
        else Queue.Clear();
        QueueChanged();
    }

    /// "1:05" / "1:02:03".
    public static string Clock(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
}

/// MusicBee's window title: "song - MusicBee" while a song is on (the title format of MusicBee's own, as shipped).
internal static class PlayerWindow
{
    private const string Suffix = " - MusicBee";

    /// The song a MusicBee title names; "" for the bare "MusicBee" (nothing on) or no window.
    public static string SongOf(string? title)
    {
        if (string.IsNullOrWhiteSpace(title) || !title.EndsWith(Suffix, StringComparison.Ordinal)) return "";
        return title[..^Suffix.Length].Trim();
    }

    /// MusicBee's windows, hidden ones too (it sits in the tray): the first title that names a song. Off the UI thread.
    public static string MusicBeeTitle()
    {
        var ids = new HashSet<uint>();
        foreach (var p in Process.GetProcessesByName("MusicBee"))
        {
            ids.Add((uint)p.Id);
            p.Dispose();
        }
        if (ids.Count == 0) return "";
        string found = "";
        Native.Win32.EnumWindows((h, _) =>
        {
            if (Native.Win32.GetWindowThreadProcessId(h, out uint pid) == 0 || !ids.Contains(pid)) return true;
            int n = Native.Win32.GetWindowTextLength(h);
            if (n <= 0) return true;
            var sb = new StringBuilder(n + 1);
            if (Native.Win32.GetWindowText(h, sb, sb.Capacity) == 0) return true;
            string song = SongOf(sb.ToString());
            if (song.Length == 0) return true;
            found = song;
            return false;
        }, IntPtr.Zero);
        return found;
    }
}
