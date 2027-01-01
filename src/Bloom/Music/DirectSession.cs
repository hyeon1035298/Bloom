using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Bloom.Core;
using Bloom.Native;
using Bloom.Ui;

namespace Bloom.Music;

/// Direct playback only. The launcher outlives the player views, including when they are all closed.
internal sealed class DirectSession(Window launcher)
{
    private MediaTransport? controls;
    private string? path;
    private int generation;
    private bool next, previous;

    public void Opened()
    {
        try
        {
            if (controls is null)
            {
                int run = ++generation;
                controls = new(new WindowInteropHelper(launcher).EnsureHandle(), button =>
                    launcher.Dispatcher.BeginInvoke(() =>
                    {
                        if (run == generation && !MusicPlayer.External && MusicPlayer.Queue.Current?.Path == path) Press(button);
                    }));
                NowPlaying.ArtCame += Cover;
            }
            string song = MusicPlayer.Queue.Current!.Path;
            bool changed = song != path;
            path = song;
            Tags(clear: changed);
            FindNeighbours();
            Playback();
            if (changed) Cover();
        }
        catch (Exception e) { Failed("media controls", e); }
    }

    public void Close()
    {
        if (controls is not { } session) return;
        generation++;
        NowPlaying.ArtCame -= Cover;
        controls = null;
        path = null;
        session.Dispose();
    }

    // The service may have restarted. The next song needs fresh interfaces.
    private void Failed(string operation, Exception error)
    {
        Close();
        Log.Error(operation, error);
    }

    private void Press(int button)
    {
        switch (button)
        {
            case MediaTransport.Play when MusicPlayer.IsPaused:
            case MediaTransport.Pause when MusicPlayer.IsPlaying:
                MusicPlayer.Toggle();
                break;
            case MediaTransport.Next when next: MusicPlayer.Next(); break;
            case MediaTransport.Previous when CanGoBack(MusicPlayer.Position): MusicPlayer.Previous(); break;
        }
    }

    // Previous also restarts the first song. While playing it need not wait for a timer to enable it.
    private bool CanGoBack(TimeSpan position) => previous || MusicPlayer.CanSeek && (MusicPlayer.IsPlaying || position > TimeSpan.Zero);

    public void QueueChanged()
    {
        if (controls is null) return;
        FindNeighbours();
        try { controls.Skips(next, CanGoBack(MusicPlayer.Position)); }
        catch (Exception e) { Failed("media buttons", e); }
    }

    private void FindNeighbours()
    {
        var queue = MusicPlayer.Queue;
        // Only advancing the queue checks for missing files. A share can take seconds to answer.
        static string? Unsupported(Track track) => AudioFiles.Reject(track.Path, true, static _ => true);
        next = queue.Find(1, Unsupported) >= 0;
        previous = queue.Find(-1, Unsupported) >= 0;
    }

    public void Playback(TimeSpan? seek = null)
    {
        if (controls is null) return;
        try
        {
            var position = seek ?? MusicPlayer.Position;
            if (seek is null) controls.Playback(MusicPlayer.IsPlaying);
            if (seek is null || !previous && !MusicPlayer.IsPlaying) controls.Skips(next, CanGoBack(position));
            controls.Timeline(position, MusicPlayer.Length);
        }
        catch (Exception e) { Failed("media playback", e); }
    }

    public void Tags(bool clear = false)
    {
        if (controls is null || MusicPlayer.Queue.Current is not { } song || song.Path != path) return;
        try { controls.Song(song.Title, song.Artist, song.Album, clear); }
        catch (Exception e) { Failed("media tags", e); }
    }

    private async void Cover()
    {
        var session = controls;
        string? song = path;
        if (session is null || MusicPlayer.Queue.Current?.Path != song) return;
        byte[] png;
        try
        {
            if (NowPlaying.ArtOf(null) is not BitmapSource art || !NowPlaying.ArtSettled(null)) return;
            png = await Task.Run(() => IconFile.Png(Icons.Fit(art, NowPlaying.ArtPixels)));
        }
        catch (Exception e)
        {
            Log.Error("media cover", e);
            return;
        }
        if (session != controls || song != path) return;
        try { session.Cover(png); }
        catch (Exception e) { Failed("media cover", e); }
    }
}
