using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Core;

namespace Bloom.Ui.Board;

/// The small picture of each listed board (BoardCoverPainter), kept in the board's thumbs folder, one for each theme.
/// Reading it and drawing it again when the board has changed since both happen one at a time on a thread of their own,
/// which ends when nothing is left to do. No board is opened for it (BoardManager.Peek).
internal static class BoardCovers
{
    /// `Name`: the picture's file. `Shown`: null when nobody waits to see it. `Pixels`: how wide it is shown.
    private sealed record Job(BoardManager Manager, string BoardId, long UpdatedAt, BoardCanvasColors Colors, string Name, int Pixels, Action<ImageSource>? Shown, Dispatcher? On);

    private static readonly object Gate = new();
    private static readonly LinkedList<Job> Jobs = new();
    private static bool working;

    /// QA: nothing is waiting to be read or drawn.
    internal static bool Idle
    {
        get
        {
            lock (Gate) return !working;
        }
    }

    /// The board's picture for a list: the kept one at once when there is one, and a new one after it when the board
    /// has changed since it was made (`updatedAt`, the board's last change). A list can hold many, so each is decoded no
    /// wider than the `pixels` it is shown at. `shown` runs on the calling thread's dispatcher. UI thread.
    public static void Load(BoardManager manager, string boardId, long updatedAt, int pixels, Action<ImageSource> shown) =>
        Add(new Job(manager, boardId, updatedAt, BoardCanvasColors.FromTheme(), FileName, pixels, shown, Dispatcher.CurrentDispatcher));

    /// Draws the board's picture again when it is out of date (the board was left, or its window stepped back). UI
    /// thread.
    public static void Renew(BoardManager manager, string boardId, long updatedAt) =>
        Add(new Job(manager, boardId, updatedAt, BoardCanvasColors.FromTheme(), FileName, 0, null, null));

    /// The file of a picture made in the theme shown.
    private static string FileName => "cover-" + (Theme.P.Dark ? "dark.png" : "light.png");

    private static void Add(Job job)
    {
        lock (Gate)
        {
            Jobs.AddLast(job);
            if (working) return;
            working = true;
        }
        // not below normal: on a busy PC such a thread gets a turn once in seconds, and the list keeps the other theme's pictures
        var thread = new Thread(Work) { IsBackground = true, Name = "board covers" };
        thread.SetApartmentState(ApartmentState.STA); // WPF's drawing wants one
        thread.Start();
    }

    private static void Work()
    {
        try
        {
            while (Next() is { } job)
            {
                try
                {
                    Run(job);
                }
                catch (Exception e)
                {
                    Log.Error("board cover", e);
                }
            }
        }
        finally
        {
            Dispatcher.CurrentDispatcher.InvokeShutdown(); // lets go of what drawing made for this thread
        }
    }

    private static Job? Next()
    {
        lock (Gate)
        {
            if (Jobs.First is { } first)
            {
                Jobs.RemoveFirst();
                return first.Value;
            }
            working = false;
            return null;
        }
    }

    private static void Run(Job job)
    {
        if (job.Manager.Store.Find(job.BoardId) is null) return;
        string dir = job.Manager.Store.BoardDir(job.BoardId);
        string file = Path.Combine(dir, BoardAssets.ThumbsFolder, job.Name);
        if (File.Exists(file))
        {
            bool fresh = new DateTimeOffset(File.GetLastWriteTimeUtc(file)).ToUnixTimeMilliseconds() >= job.UpdatedAt;
            if (fresh && job.Shown is null) return;
            BitmapSource? kept = job.Shown is null ? null : Read(file, job.Pixels);
            if (kept is not null) Show(job, kept);
            if (fresh && kept is not null) return;
        }

        if (job.Manager.Peek(job.BoardId) is not { } doc) return;
        var picture = BoardCoverPainter.Paint(doc, dir, job.Colors);
        // the board may have changed again while it was drawn: the file is as old as what it shows
        Write(dir, file, picture, Math.Max(job.UpdatedAt, doc.Meta.UpdatedAt));
        if (job.Shown is not null) Show(job, Read(file, job.Pixels) ?? picture);
    }

    private static void Show(Job job, ImageSource picture)
    {
        if (job.Shown is { } shown) _ = job.On!.BeginInvoke(DispatcherPriority.Background, () => shown(picture));
    }

    private static BitmapSource? Read(string file, int pixels)
    {
        try
        {
            // read whole first: a file held open while it is decoded would keep its board from moving to the trash
            using var stream = new MemoryStream();
            using (var kept = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) kept.CopyTo(stream);
            stream.Position = 0;
            // a BitmapFrame would keep its decoder, which belongs to this thread
            var image = new BitmapImage();
            image.BeginInit();
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            image.CacheOption = BitmapCacheOption.OnLoad;
            if (pixels < BoardCoverPainter.PixelWidth) image.DecodePixelWidth = pixels;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException)
        {
            return null; // drawn again below
        }
    }

    /// Only into a board that is still there: one just moved to the trash must not get its folder back. The file's time
    /// is `updatedAt`, the board's last change in the picture, which Run compares with the board's.
    private static void Write(string dir, string file, BitmapSource picture, long updatedAt)
    {
        try
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(picture));
            using var png = new MemoryStream(); // encoded before the file is opened, for the reason Read gives
            encoder.Save(png);
            if (!File.Exists(Path.Combine(dir, BoardStore.BoardFileName))) return;
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            AtomicFile.WriteBytes(file, png.ToArray(), durable: false);
            File.SetLastWriteTimeUtc(file, DateTimeOffset.FromUnixTimeMilliseconds(updatedAt).UtcDateTime);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("board cover write", e);
        }
    }
}
