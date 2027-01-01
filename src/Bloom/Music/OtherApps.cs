using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Native;

namespace Bloom.Music;

/// 다른 앱: what other programs tell Windows they play (Spotify, a browser playing YouTube, …), shown in the mini player
/// and steered through their own media buttons — Bloom never plays it. Asked once a second while the mini player is open
/// with the direct way (MusicPlayer's watch), forgotten when it closes but for which app played; nothing is sent. What is
/// pressed shows at once, before the app has done it (AppSong). UI thread only.
internal static class OtherApps
{
    private static readonly AppSongs Songs = new();

    /// The sessions that have a song, in Windows' order.
    public static IReadOnlyList<MediaNow> Sessions => Songs.All;

    /// The one the player shows on top when Bloom itself plays nothing.
    public static MediaNow? Current => Songs.Current;

    private static bool polling;
    private static int generation;

    /// QA and tests: how a made-up app answers a press, in the place of Windows' sessions, which are then neither asked nor
    /// steered.
    private static Func<Task<bool>>? madeUp;

    /// Tests: Windows' sessions are never asked, so a song another app on this PC plays meanwhile cannot come into a
    /// test's player. A made-up one (SetForQa) still shows.
    internal static bool NoneForQa;

    /// Each session's picture: for which song it was asked, how often, and what there is: that of the song before until its own
    /// comes, so a cover never gives way to an empty square between two songs. `settled`: its own came, or it has none.
    private static readonly Dictionary<string, (string song, ImageSource? image, int asked, bool settled)> Arts = new();

    /// A picture an app has not given yet (a browser loads it a moment after the title) is asked for this often.
    private const int ArtTries = 3;

    // Closing the player forgets the session, but the prepared home can still display its frozen cover: the same
    // thumbnail, told by the hash of its bytes, is that one. Not held alive.
    private static Tuple<byte[], WeakReference<ImageSource>>? lastCover;

    /// The apps' names as the Start menu shows them, read once each.
    private static readonly ConcurrentDictionary<string, string> Names = new();

    public static async Task Poll()
    {
        if (polling || madeUp is not null || NoneForQa || Core.Demo.On) return; // recording mode: no song of this PC (SetForQa's, if any, stays)
        int view = generation;
        polling = true;
        try
        {
            var all = await MediaSession.AllAsync();
            if (view != generation || !MusicPlayer.Watched || MusicPlayer.External) return;
            var fresh = all.Where(s => s.Title.Length > 0 && s.Status != MediaStatus.Closed && !MediaSession.Matches(PlayerWays.Direct, s.App)).ToList();
            var unnamed = fresh.Select(s => s.App).Where(a => !Names.ContainsKey(a)).Distinct().ToList();
            if (unnamed.Count > 0) await Task.Run(() => unnamed.ForEach(a => Names[a] = ShellName(a) ?? CleanName(a)));
            if (view != generation) return;
            Songs.Take(fresh, DateTime.UtcNow);
            foreach (var s in fresh)
            {
                await Picture(s);
                if (view != generation) return;
            }
            foreach (string gone in Arts.Keys.Where(a => !Sessions.Any(s => s.SessionKey == a)).ToList()) Arts.Remove(gone);
        }
        finally
        {
            polling = false;
        }
    }

    /// QA pictures and tests: a made-up app's song, which stays until Forget, and how that app answers a press (null: it
    /// takes it).
    public static void SetForQa(MediaNow song, Func<Task<bool>>? press = null) => SetForQa([song], press);

    public static void SetForQa(IReadOnlyList<MediaNow> songs, Func<Task<bool>>? press = null)
    {
        Forget();
        madeUp = press ?? (() => Task.FromResult(true));
        Songs.Take(songs, DateTime.UtcNow);
    }

    /// The mini player closed: no song is held (the pictures neither).
    public static void Forget()
    {
        generation++; // an answer for a closed view is stale even if another has opened since
        madeUp = null;
        Songs.Forget();
        Arts.Clear();
    }

    private static string Song(MediaNow s) => s.Title + "\n" + s.Artist + "\n" + s.Album;

    private static async Task Picture(MediaNow s)
    {
        string song = Song(s);
        if (Arts.TryGetValue(s.SessionKey, out var had) && had.song == song && had.settled) return;
        int asked = had.song == song ? had.asked + 1 : 1;
        Arts[s.SessionKey] = (song, had.image, asked, false);
        using var bytes = await MediaSession.ThumbnailAsync(s);
        var image = bytes is not null && Still() ? await Task.Run(() => Decode(bytes)) : null;
        if (!Still()) return; // the song changed or the view closed meanwhile
        if (image is not null || asked >= ArtTries) Arts[s.SessionKey] = (song, image, asked, true);

        bool Still() => Arts.TryGetValue(s.SessionKey, out var now) && now.song == song;
    }

    /// The thumbnail's bytes as a picture NowPlaying.ArtPixels high, or null (not a picture WPF reads). Off the UI thread: frozen,
    /// so the UI thread can show it.
    internal static ImageSource? Decode(ThumbnailStream bytes)
    {
        byte[] hash = SHA256.HashData(bytes);
        bytes.Position = 0;
        if (lastCover is (var last, var picture) && hash.AsSpan().SequenceEqual(last) && picture.TryGetTarget(out var cover)) return cover;
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelHeight = NowPlaying.ArtPixels;
            image.StreamSource = bytes;
            image.EndInit();
            image.Freeze();
            lastCover = new(hash, new(image));
            return image;
        }
        catch (Exception e) when (e is NotSupportedException or FileFormatException or IOException or ArgumentException or InvalidOperationException or COMException)
        {
            return null;
        }
    }

    /// The picture to show with the app's song: its own, that of the song before while its own is on its way, or null.
    public static ImageSource? ArtOf(MediaNow s) => Arts.TryGetValue(s.SessionKey, out var a) ? a.image : null;

    /// The picture is the song's own, or it is known to have none.
    public static bool ArtSettled(MediaNow s) => Arts.TryGetValue(s.SessionKey, out var a) && a.settled && a.song == Song(s);

    public static string NameOf(string app) => Names.TryGetValue(app, out string? name) ? name : CleanName(app);

    /// Where the song is now: where the app last said, moved on by the time since while it plays.
    public static TimeSpan PositionOf(MediaNow s, DateTime now)
    {
        var p = s.Position;
        if (s.Playing && now > s.At)
        {
            var elapsed = now - s.At;
            p = p > TimeSpan.MaxValue - elapsed ? TimeSpan.MaxValue : p + elapsed;
        }
        if (s.Length > TimeSpan.Zero && p > s.Length) p = s.Length;
        return p < TimeSpan.Zero ? TimeSpan.Zero : p;
    }

    // ── the app's buttons: what comes of them shows now, and the app is asked again a moment later for how it stands ──
    public static void Press(MediaNow s, PlayerOp op) => _ = Sent(Songs.Press(s, op, DateTime.UtcNow), () => MediaSession.PressAsync(s, op));

    public static void Seek(MediaNow s, double fraction)
    {
        var to = TimeSpan.FromTicks((long)(s.Length.Ticks * Math.Clamp(fraction, 0, 1)));
        _ = Sent(Songs.Seek(s, to, DateTime.UtcNow), () => MediaSession.SeekAsync(s, s.Start + to));
    }

    public static void ToggleShuffle(MediaNow s)
    {
        bool on = s.Shuffle != true;
        _ = Sent(Songs.Shuffle(s, on, DateTime.UtcNow), () => MediaSession.ShuffleAsync(s, on));
    }

    /// Off → all → one → off, as Bloom's own.
    public static void CycleRepeat(MediaNow s)
    {
        var next = s.Repeat switch { Repeat.Off => Repeat.All, Repeat.All => Repeat.One, _ => Repeat.Off };
        _ = Sent(Songs.RepeatAs(s, next, DateTime.UtcNow), () => MediaSession.RepeatAsync(s, next));
    }

    /// `undo`: what was pressed shows no more, for an app that says no.
    private static async Task Sent(Action undo, Func<Task<bool>> press)
    {
        int view = generation;
        MusicPlayer.Announce();
        bool accepted = await (madeUp ?? press)();
        if (view != generation) return;
        if (!accepted)
        {
            undo();
            MusicPlayer.Announce();
        }
        await Task.Delay(350);
        if (view != generation || !MusicPlayer.Watched) return;
        await Poll();
        if (view == generation) MusicPlayer.Announce();
    }

    /// A readable name from an app's id when the Start menu knows none: "Spotify.exe" → "Spotify", "Pkg_hash!App" →
    /// "App", "{folder}\VLC\vlc.exe" → "Vlc", "chrome" → "Chrome".
    public static string CleanName(string app)
    {
        string s = app;
        int bang = s.LastIndexOf('!');
        if (bang >= 0) s = s[(bang + 1)..];
        int slash = Math.Max(s.LastIndexOf('\\'), s.LastIndexOf('/'));
        if (slash >= 0) s = s[(slash + 1)..];
        if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s[..^4];
        int dot = s.LastIndexOf('.');
        if (dot >= 0 && dot < s.Length - 1) s = s[(dot + 1)..];
        s = s.Trim();
        return s.Length == 0 ? app : char.ToUpperInvariant(s[0]) + s[1..];
    }

    /// The name the Start menu shows for the app (shell:AppsFolder), or null. Off the UI thread.
    internal static string? ShellName(string app)
    {
        if (ShellCom.SHCreateItemFromParsingName(@"shell:AppsFolder\" + app, IntPtr.Zero, ShellCom.IID_IShellItem, out IntPtr pointer) != 0 || pointer == IntPtr.Zero) return null;
        try
        {
            var item = (IShellItem)Marshal.GetObjectForIUnknown(pointer);
            try
            {
                string? name = ShellCom.Name(item, ShellCom.SIGDN_NORMALDISPLAY);
                return string.IsNullOrWhiteSpace(name) || name.Contains('\\') || name.Contains("AppsFolder", StringComparison.OrdinalIgnoreCase) ? null : name.Trim();
            }
            finally
            {
                Marshal.ReleaseComObject(item);
            }
        }
        finally
        {
            Marshal.Release(pointer);
        }
    }
}
