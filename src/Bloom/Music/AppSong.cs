using System;
using System.Collections.Generic;

namespace Bloom.Music;

/// One app's song as the player shows it: the app's last answer put right, and over it what was pressed until the app tells
/// the same. An app does what it is asked a moment later and tells of it later still, so an answer just after a press can
/// be from before it. It asks nothing and has no clock of its own: the answers and the time are handed to it.
internal sealed class AppSong
{
    /// How long an answer that knows nothing of a press yet is passed over: two or three looks. After it the app is right,
    /// so a press it did not take goes back. The next song has to be opened first, which takes longer.
    public static readonly TimeSpan Wait = TimeSpan.FromSeconds(2), OpenWait = TimeSpan.FromSeconds(4);

    /// Two places in a song this near are the same one, told at two moments.
    private static readonly TimeSpan Near = TimeSpan.FromSeconds(1.5);

    /// Up to here a new song's time is taken as it is: starting it over would change little.
    private static readonly TimeSpan JustBegun = TimeSpan.FromSeconds(3);

    private enum What { State, Place, Shuffle, Repeat }

    /// Something pressed that the app has not told yet: what it makes of the song, by what an answer is known to be of after
    /// it, and until when it holds. `Opens`: another song is on its way.
    private sealed record Pressed(What What, Func<MediaNow, MediaNow> Put, Func<MediaNow, DateTime, bool> Told, DateTime Until, bool Opens = false);

    private readonly List<Pressed> pressed = new();

    /// The app's last answer as it came, and the same put right (Right).
    private MediaNow told, said;

    public AppSong(MediaNow answer) => Shown = told = said = answer;

    public string SessionKey => told.SessionKey;

    public MediaNow Shown { get; private set; }

    /// The next song was asked for and the app may be between the two, when some tell of none at all.
    public bool IsOpening(DateTime now) => pressed.Exists(p => p.Opens && now < p.Until);

    /// What the app told when it was asked at `now`.
    public void Take(MediaNow answer, DateTime now)
    {
        // between two songs it says neither: it plays or not as before
        if (answer.Status == MediaStatus.Changing) answer = answer with { Status = told.Status };
        var done = pressed.FindAll(p => p.Told(answer, now));
        bool nothingNew = SameSong(answer, told) && SameTime(answer, told);
        said = Right(answer, now, done.Exists(p => p.What == What.Place));
        // it stopped or went on as pressed and tells no new time: where it was when that was pressed
        if (nothingNew && done.Find(p => p.What == What.State) is { } state) said = state.Put(said) with { Status = answer.Status };
        told = answer;
        pressed.RemoveAll(p => done.Contains(p) || now >= p.Until);
        Show();
    }

    // ── what is pressed shows at once; each gives back what takes it away again, for an app that refuses ────────
    public Action Press(PlayerOp op, DateTime now)
    {
        switch (op)
        {
            case PlayerOp.Toggle: return Turn(Shown.Playing ? MediaStatus.Paused : MediaStatus.Playing, now);
            case PlayerOp.Stop: return Turn(MediaStatus.Stopped, now);
            case PlayerOp.Next or PlayerOp.Previous:
                pressed.RemoveAll(p => p.What == What.State); // the song that comes plays or not as the app likes
                return Go(TimeSpan.Zero, s => s, now, true);
            default: return () => { };
        }
    }

    /// Another song was asked for by name (a file the player is to play).
    public Action Open(string title, string artist, DateTime now)
    {
        pressed.RemoveAll(p => p.What == What.State);
        return Go(TimeSpan.Zero, s => s with { Title = title, Artist = artist, Album = "", Status = MediaStatus.Playing }, now, true);
    }

    public Action Seek(TimeSpan to, DateTime now) => Go(to, s => s, now, false);

    public Action Shuffle(bool on, DateTime now) => Hold(new(What.Shuffle, s => s with { Shuffle = on }, (a, _) => a.Shuffle == on, now + Wait));

    public Action RepeatAs(Repeat repeat, DateTime now) => Hold(new(What.Repeat, s => s with { Repeat = repeat }, (a, _) => a.Repeat == repeat, now + Wait));

    private Action Turn(MediaStatus to, DateTime now)
    {
        var place = OtherApps.PositionOf(Shown, now);
        bool playing = to == MediaStatus.Playing;
        return Hold(new(What.State, s => s with { Status = to, Position = place, At = now }, (a, _) => a.Playing == playing, now + Wait));
    }

    /// To a place in the song, or to the start of another (`opens`), where the time stands until the app tells of it. An
    /// answer is of after the press when it names another song, or a new time that does not go on from where the song was.
    private Action Go(TimeSpan to, Func<MediaNow, MediaNow> look, DateTime now, bool opens)
    {
        var before = told;
        var until = now + (opens ? OpenWait : Wait);
        MediaNow Put(MediaNow s) => look(s) with { Position = to, At = opens ? until : now };
        return Hold(new(What.Place, Put, Told, until, opens));

        bool Told(MediaNow a, DateTime at)
        {
            if (!SameSong(a, before)) return true;
            if (SameTime(a, before)) return false;
            var there = OtherApps.PositionOf(a, at);
            return IsNear(there, OtherApps.PositionOf(Put(a), at)) || !IsNear(there, OtherApps.PositionOf(before, at));
        }
    }

    private Action Hold(Pressed press)
    {
        pressed.RemoveAll(p => p.What == press.What);
        pressed.Add(press);
        Show();
        return () =>
        {
            if (pressed.Remove(press)) Show();
        };
    }

    private void Show()
    {
        var s = said;
        foreach (var p in pressed) s = p.Put(s);
        Shown = s;
    }

    /// The answer with the time the song is really at. `sought`: it is where a press sent it, whatever stood there before.
    private MediaNow Right(MediaNow answer, DateTime now, bool sought)
    {
        var there = OtherApps.PositionOf(answer, now);
        if (!SameSong(answer, told))
        {
            // some tell the new song with the time the last one had come to, and the right one only at the next pause or seek
            bool lastOnes = there >= JustBegun && (SameTime(answer, told) || (answer.Length != told.Length && IsNear(there, OtherApps.PositionOf(told, now))));
            return lastOnes ? answer with { Position = TimeSpan.Zero, At = now } : answer;
        }
        var here = OtherApps.PositionOf(said, now);
        // no new time: it goes on from where it is, or stands there from now on
        if (SameTime(answer, told)) return answer.Playing == said.Playing ? answer with { Position = said.Position, At = said.At } : answer with { Position = here, At = now };
        // a report that comes late is a little behind: the time stands until the app has caught up, and never ticks back
        if (!sought && answer.Playing && said.Playing && there < here && IsNear(there, here)) return answer with { Position = here, At = now + (here - there) };
        return answer;
    }

    private static bool SameSong(MediaNow a, MediaNow b) => a.Title == b.Title && a.Artist == b.Artist;

    private static bool SameTime(MediaNow a, MediaNow b) => a.Position == b.Position && a.At == b.At;

    private static bool IsNear(TimeSpan a, TimeSpan b) => (a - b).Duration() <= Near;
}
