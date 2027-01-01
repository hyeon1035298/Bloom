using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Bloom.Ui;

/// An animated WebP (바뀐 점's pictures), played while it is on screen and not scrolled away. Windows' WebP codec hands out every frame
/// already put together on the whole picture but neither how long each one shows nor what it changes, so those are read
/// from the file's ANMF chunks. One frame is decoded at a time into one bitmap: a long loop holds no more memory than a
/// still, and what a frame leaves as it was is not drawn again. With animations off it shows one moment of the loop and
/// plays while the pointer is on it (as AddonArt does).
/// The bitmap stays Bgra32, the format the codec's frames come in (their round corners are part see-through): a
/// premultiplied one would need a converter made for every frame or the pixels multiplied here, on the UI thread.
internal sealed class AnimatedPicture : Image
{
    /// That moment of the loop (0–1): most pictures show their point a little before the middle.
    private const double Still = 0.45;

    private readonly BitmapDecoder decoder;
    private readonly int[] times;
    private readonly Int32Rect[] parts;
    private readonly WriteableBitmap canvas;
    private readonly MinimizedWatch window;
    private int frame = -1;
    private DispatcherTimer? timer;
    private ScrollViewer? page; // what it scrolls in
    private bool pointed;

    public AnimatedPicture(byte[] webp)
    {
        decoder = BitmapDecoder.Create(new MemoryStream(webp, false), BitmapCreateOptions.None, BitmapCacheOption.None);
        times = FrameTimes(webp, decoder.Frames.Count);
        var first = decoder.Frames[0];
        parts = FrameParts(webp, times.Length, first.PixelWidth, first.PixelHeight);
        canvas = new WriteableBitmap(first.PixelWidth, first.PixelHeight, 96, 96, PixelFormats.Bgra32, null);
        window = new MinimizedWatch(this, Run);
        // one that is going to play begins at its start: the codec puts every frame before the one asked for together first
        Show(Motion.Moves ? 0 : StillFrame());
        Source = canvas;
        Stretch = Stretch.Uniform;
        StretchDirection = StretchDirection.DownOnly;
        HorizontalAlignment = HorizontalAlignment.Left;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        SizeChanged += (_, _) =>
        {
            Clip = new RectangleGeometry(new Rect(RenderSize), 10, 10);
            Run();
        };
        Loaded += (_, _) => In(Page());
        Unloaded += (_, _) => In(null);
        IsVisibleChanged += (_, _) => Run();
        MouseEnter += (_, _) => Point(true);
        MouseLeave += (_, _) => Point(false);
    }

    public int Frames => times.Length;

    /// How long each frame shows, in milliseconds: the ANMF chunks' durations, in order (12 bytes into each). 40 ms a
    /// frame when the file has another count of them than the codec gave.
    internal static int[] FrameTimes(byte[] webp, int count)
    {
        var found = FrameData(webp).Select(at => Number(webp, at + 12)).ToList();
        if (found.Count != count) return Array.ConvertAll(new int[Math.Max(count, 1)], _ => 40);
        // a frame shorter than a screen refresh would never be seen; browsers stretch such ones too
        return found.ConvertAll(t => Math.Max(t, 20)).ToArray();
    }

    /// What each frame changes on the whole picture when it follows the one before it: its own place, and that of the
    /// one before when that is cleared away first. The whole picture for the first frame, and for every frame when the
    /// file has another count of them than the codec gave.
    internal static Int32Rect[] FrameParts(byte[] webp, int count, int width, int height)
    {
        var parts = new Int32Rect[count];
        Array.Fill(parts, new Int32Rect(0, 0, width, height));
        var data = FrameData(webp).ToList();
        if (data.Count != count) return parts;
        for (int i = 1; i < count; i++)
        {
            var part = Place(webp, data[i]);
            if ((webp[data[i - 1] + 15] & 1) != 0) part.Union(Place(webp, data[i - 1]));
            part.Inflate(Seam, Seam);
            part.Intersect(new Rect(0, 0, width, height));
            if (!part.IsEmpty) parts[i] = new Int32Rect((int)part.X, (int)part.Y, (int)part.Width, (int)part.Height);
        }
        return parts;
    }

    /// Pixels round a changed part that go with it: the picture is drawn smaller than it is, and there each pixel takes
    /// from its neighbours.
    private const int Seam = 4;

    /// Where a frame lies on the whole picture: its ANMF chunk begins with the place in steps of two pixels, then the
    /// width and height less one.
    private static Rect Place(byte[] webp, int at) =>
        new(2 * Number(webp, at), 2 * Number(webp, at + 3), Number(webp, at + 6) + 1, Number(webp, at + 9) + 1);

    private static int Number(byte[] webp, int at) => webp[at] | webp[at + 1] << 8 | webp[at + 2] << 16;

    /// Where the data of each frame (ANMF chunk) begins, in order; none when the file is no WebP.
    private static IEnumerable<int> FrameData(byte[] webp)
    {
        if (webp.Length < 12 || !webp.AsSpan(0, 4).SequenceEqual("RIFF"u8) || !webp.AsSpan(8, 4).SequenceEqual("WEBP"u8)) yield break;
        for (long at = 12; at + 8 <= webp.Length;)
        {
            long size = BitConverter.ToUInt32(webp, (int)at + 4);
            if (webp.AsSpan((int)at, 4).SequenceEqual("ANMF"u8) && size >= 16 && at + 8 + size <= webp.Length) yield return (int)at + 8;
            at += 8 + size + (size & 1);
        }
    }

    /// The frame showing at Still of the loop.
    private int StillFrame()
    {
        long total = 0, at = 0;
        foreach (int t in times) total += t;
        for (int i = 0; i < times.Length; i++)
        {
            at += times[i];
            if (at > total * Still) return i;
        }
        return 0;
    }

    internal void Show(int i)
    {
        if (i == frame) return;
        var part = i == frame + 1 ? parts[i] : parts[0]; // out of order all of it may differ
        frame = i;
        BitmapSource f = decoder.Frames[i];
        if (f.Format != PixelFormats.Bgra32) f = new FormatConvertedBitmap(f, PixelFormats.Bgra32, null, 0);
        // decoded straight into the picture's own pixels: no array the size of a frame beside it. Whole rows, because the
        // codec asks for room for them
        var rows = new Int32Rect(0, part.Y, canvas.PixelWidth, part.Height);
        canvas.Lock();
        try
        {
            f.CopyPixels(rows, canvas.BackBuffer + part.Y * canvas.BackBufferStride, canvas.BackBufferStride * part.Height, canvas.BackBufferStride);
            canvas.AddDirtyRect(part);
        }
        finally
        {
            canvas.Unlock();
        }
    }

    private ScrollViewer? Page()
    {
        for (DependencyObject? over = this; over is not null; over = VisualTreeHelper.GetParent(over))
            if (over is ScrollViewer scroll) return scroll;
        return null;
    }

    private void In(ScrollViewer? scroll)
    {
        if (page is not null) page.ScrollChanged -= Scrolled;
        page = scroll;
        if (page is not null) page.ScrollChanged += Scrolled;
        Run();
    }

    private void Scrolled(object sender, ScrollChangedEventArgs e) => Run();

    /// Some of it is in the part of the page that shows.
    private bool InSight => page is null || page.IsAncestorOf(this)
        && TransformToAncestor(page).TransformBounds(new Rect(RenderSize)) is var box && box.Bottom > 0 && box.Top < page.ActualHeight;

    private void Point(bool on)
    {
        if (pointed == on) return;
        pointed = on;
        Run();
    }

    /// Plays while on screen (its window not minimized, the page not scrolled past it) and things may move (or it is
    /// pointed at); otherwise stops on its still moment.
    private void Run()
    {
        bool moves = Motion.Moves, go = IsLoaded && IsVisible && !window.Minimized && times.Length > 1 && (moves || pointed) && InSight;
        if (go && timer is null)
        {
            if (!moves) Show(0); // pointed at with animations off: from the start each time
            timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(times[frame]) };
            timer.Tick += (_, _) =>
            {
                Show((frame + 1) % times.Length);
                timer!.Interval = TimeSpan.FromMilliseconds(times[frame]);
            };
            timer.Start();
        }
        else if (!go && timer is not null)
        {
            timer.Stop();
            timer = null;
            if (!moves) Show(StillFrame());
        }
    }
}
