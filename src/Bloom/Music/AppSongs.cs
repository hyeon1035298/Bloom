using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Music;

/// The songs of the other apps as the player shows them (AppSong), in Windows' order, from what the apps told last and what
/// was pressed since. Like each song it is handed the answers and the time.
internal sealed class AppSongs
{
    private List<AppSong> songs = new();

    /// Each session that has a song: whether it played at the last look, and when it was first seen to. Kept while nothing is
    /// shown, so that what began to play meanwhile is known as the newer one.
    private readonly Dictionary<string, (bool Plays, DateTime Began)> seen = new();

    /// The app on top whose button was pressed last, and when.
    private (string Key, DateTime At)? hand;

    /// A play from the list leads only while it is shown as playing, until the app confirms it.
    private (string Key, DateTime At)? starting;

    public IReadOnlyList<MediaNow> All { get; private set; } = Array.Empty<MediaNow>();

    /// The one the player shows on top: of those that play the one that began last, so a silent video in a browser does not
    /// stand before the music put on after it. One paused there by hand stays, to go on with, until another begins. Where
    /// that does not tell (the first look, or none ever played) the one Windows gives the media keys to, else the first.
    public MediaNow? Current
    {
        get
        {
            if (All.Count == 0) return null;
            if (All.Count == 1) return All[0];
            if (hand is { } h && All.FirstOrDefault(s => s.SessionKey == h.Key) is { } held && !All.Any(s => s.SessionKey != h.Key && s.Playing && Began(s) > h.At)) return held;
            return All.OrderByDescending(s => s.Playing).ThenByDescending(Began).ThenByDescending(s => s.HasKeys).FirstOrDefault();
        }
    }

    private DateTime Began(MediaNow s) => s.Playing && starting is { } p && s.SessionKey == p.Key ? p.At :
        seen.TryGetValue(s.SessionKey, out var a) ? a.Began : DateTime.MinValue;

    /// What Windows listed when it was asked at `now`.
    public void Take(IReadOnlyList<MediaNow> answers, DateTime now)
    {
        foreach (string gone in seen.Keys.Where(a => !answers.Any(s => s.SessionKey == a)).ToList()) seen.Remove(gone);
        foreach (var app in answers.GroupBy(s => s.SessionKey))
        {
            var last = seen.GetValueOrDefault(app.Key);
            bool plays = app.Any(s => s.Playing || (s.Status == MediaStatus.Changing && last.Plays));
            seen[app.Key] = (plays, plays && !last.Plays ? now : last.Began);
        }
        var had = songs;
        songs = new();
        foreach (var answer in answers)
        {
            var song = had.Find(s => s.SessionKey == answer.SessionKey);
            if (song is null) song = new(answer);
            else
            {
                had.Remove(song);
                song.Take(answer, now);
            }
            songs.Add(song);
        }
        // a browser lets go of one song before it has the next: the one left stays until then
        songs.AddRange(had.Where(s => s.IsOpening(now)));
        Show();
        if (starting is { } p && (seen.GetValueOrDefault(p.Key).Plays || !All.Any(s => s.SessionKey == p.Key && s.Playing))) starting = null;
        if (hand is { } h && (!All.Any(s => s.SessionKey == h.Key) || seen.Any(a => a.Key != h.Key && a.Value.Plays && a.Value.Began > h.At))) hand = null;
    }

    // ── what is pressed shows at once; each gives back what takes it away again ─────────────────────────────────
    public Action Press(MediaNow song, PlayerOp op, DateTime now)
    {
        bool onTop = Current?.SessionKey == song.SessionKey;
        var its = Of(song);
        var undo = Shown(its.Press(op, now));
        if (!onTop && op == PlayerOp.Toggle && its.Shown.Playing) starting = (song.SessionKey, now);
        else if (onTop || its.Shown.Playing) hand = (song.SessionKey, now);
        return undo;
    }

    public Action Seek(MediaNow song, TimeSpan to, DateTime now) => Shown(Of(song).Seek(to, now));

    public Action Shuffle(MediaNow song, bool on, DateTime now) => Shown(Of(song).Shuffle(on, now));

    public Action RepeatAs(MediaNow song, Repeat repeat, DateTime now) => Shown(Of(song).RepeatAs(repeat, now));

    /// No song is held any more, only which app played.
    public void Forget()
    {
        songs.Clear();
        hand = starting = null;
        Show();
    }

    private Action Shown(Action undo)
    {
        Show();
        return () =>
        {
            undo();
            Show();
        };
    }

    /// The app's song, or `song`, which a view showed before Windows was asked again.
    private AppSong Of(MediaNow song)
    {
        if (songs.Find(s => s.SessionKey == song.SessionKey) is { } known) return known;
        var added = new AppSong(song);
        songs.Add(added);
        return added;
    }

    private void Show() => All = songs.ConvertAll(s => s.Shown);
}
