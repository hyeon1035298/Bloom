using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Media;
using Bloom.App;

namespace Bloom.Music;

/// Playing the file itself (직접): WPF's MediaPlayer, the queue walked forward and back, the tags read on the side.
internal static partial class MusicPlayer
{
    // ── direct playing ──────────────────────────────────────────────────────────────────────────
    internal static DirectSession? Session { private get; set; }

    private static string? Reject(Track t) => AudioFiles.Reject(t.Path, !External, File.Exists);

    private static void QueueChanged()
    {
        Session?.QueueChanged();
        Changed?.Invoke();
    }

    private static MediaPlayer Media()
    {
        if (media is not null) return media;
        media = new MediaPlayer { Volume = Volume / 100.0 };
        media.MediaOpened += (s, _) =>
        {
            if (!ReferenceEquals(s, media)) return; // one closed by a stop, late
            opened = true;
            failedRun = 0;
            if (media!.NaturalDuration.HasTimeSpan) length = media.NaturalDuration.TimeSpan;
            Session?.Opened();
            Changed?.Invoke();
        };
        media.MediaEnded += (s, _) =>
        {
            if (ReferenceEquals(s, media)) Ended();
        };
        media.MediaFailed += (s, e) =>
        {
            if (!ReferenceEquals(s, media)) return;
            var t = Queue.Current;
            playing = paused = opened = false;
            Session?.Close();
            if (t is not null) Skipped(new List<(Track, string)> { (t, Tr("열 수 없는 파일입니다", "Cannot open this file") + (e.ErrorException is { } ex ? ", " + ex.Message : "")) }, true);
            if (++failedRun < Queue.Items.Count) Advance(1);
            else Changed?.Invoke(); // none of them opens
        };
        return media;
    }

    /// Plays the song at that place (already checked: an audio file Media Foundation opens, there).
    private static void Start(int i)
    {
        Queue.Index = i;
        var t = Queue.Items[i];
        var m = Media();
        length = t.Duration > 0 ? TimeSpan.FromSeconds(t.Duration) : TimeSpan.Zero;
        opened = false;
        playing = true;
        paused = false;
        m.Open(AudioFiles.ToUri(AudioFiles.Resolve(t.Path)!));
        m.Volume = Volume / 100.0;
        m.Play();
        Changed?.Invoke();
    }

    /// A song played to its end: 한 곡 반복 plays it again, else the next.
    private static void Ended()
    {
        if (Queue.Repeat == Repeat.One && Queue.Current is { } t && Reject(t) is null) Start(Queue.Index);
        else Advance(1);
    }

    /// The next (1) or previous (-1) song that can be played; what was passed over is told once. None: stops at the end.
    /// Going round the end (반복) starts a new round of 무작위.
    private static void Advance(int step)
    {
        var skipped = new List<(Track, string)>();
        int i = Queue.Find(step, Reject, skipped, out bool wrapped);
        Skipped(skipped, true);
        if (i >= 0)
        {
            if (wrapped && step > 0) Queue.Reshuffle(i);
            Start(i);
        }
        else if (step > 0)
        {
            StopDirect();
            if (Queue.Items.Count > 0) Queue.Index = Queue.Last;
            Changed?.Invoke();
        }
        else Seek(0);
    }

    /// Reads the songs' tags off the UI thread, a few at a time, each put in its place in the queue as it comes (the
    /// file's name shows meanwhile).
    private static async Task Tag(IReadOnlyList<Track> tracks)
    {
        for (int from = 0; from < tracks.Count; from += 16)
        {
            int start = from;
            var read = await Task.Run(() =>
            {
                var done = new List<(Track old, Track now)>();
                for (int i = start; i < Math.Min(start + 16, tracks.Count); i++) done.Add((tracks[i], AudioTags.Read(tracks[i])));
                return done;
            });
            var current = Queue.Current;
            bool any = false;
            foreach (var (old, now) in read)
                if (!ReferenceEquals(old, now) && Queue.Replace(old, now)) any = true;
            if (!ReferenceEquals(current, Queue.Current)) Session?.Tags();
            if (any) Changed?.Invoke();
        }
    }

    /// Stopped (the stop button, or the end of the queue): the player is closed, not kept, so Media Foundation's decoder
    /// and audio buffers go now; the next song makes a new one. A pause keeps it (the place in the song).
    internal static void StopDirect()
    {
        Session?.Close();
        media?.Close();
        media = null;
        playing = paused = opened = false;
    }

    /// One card for a run of songs that were not played (and the line under the song).
    private static void Skipped(List<(Track track, string reason)> list, bool passedOver)
    {
        if (list.Count == 0) return;
        string title = list.Count == 1 ? list[0].track.Line : Tr($"{list.Count}곡", $"{list.Count} tracks");
        string head = passedOver ? Tr("건너뛰었습니다", "Skipped") : Tr("재생하지 않았습니다", "Not played");
        Note = list[0].reason;
        Notices.Result(false, Tr("미니 플레이어", "Mini Player"), $"{head}, {title}", list[0].reason);
        Changed?.Invoke();
    }
}
