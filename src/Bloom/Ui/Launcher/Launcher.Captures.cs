using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// Only the open list owns its folder read and its small pictures. Typing filters the same rows.
internal sealed partial class Launcher
{
    private CancellationTokenSource? captureRead;
    private List<(ResultItem Item, MatchTarget Match)>? captureRows;
    private bool folderAway, readingThumb;

    internal void ReloadCaptures() => Go(Mode.Captures, box.Text);

    private List<Section> CaptureList(string text)
    {
        if (captureRead is null)
        {
            captureRead = new();
            scroll.ScrollChanged += CaptureScrolled;
            _ = ReadCaptures(captureRead.Token);
        }
        if (captureRows is not null) Dispatcher.InvokeAsync(ShowCaptureIcons, DispatcherPriority.Background);
        return Engine.CapturesView(text, captureRows, folderAway);
    }

    private void LeaveCaptures()
    {
        if (captureRead is null) return;
        scroll.ScrollChanged -= CaptureScrolled;
        captureRead.Cancel();
        captureRead.Dispose();
        captureRead = null;
        captureRows = null;
        readingThumb = folderAway = false;
        // Chat doesn't draw a new list, so it mustn't inherit this one's pictures or pending slices.
        ++renderVersion;
        drawTo = null;
        sections = [];
        ClearRows();
    }

    private async Task ReadCaptures(CancellationToken stop)
    {
        // A shortcut can open straight into this view. Let its first frame through before touching either drive.
        await Dispatcher.Yield(DispatcherPriority.Background);
        if (stop.IsCancellationRequested || !IsShowing) return;
        try
        {
            var copies = await Task.Run(() => RecentCapture.Copies(Host.LensDir, stop), stop);
            var read = Task.Run(() =>
            {
                string folder = CaptureFolder.Current;
                return Engine.MayPreviewPath(folder) ? RecentCapture.Read(folder, copies, stop) : (copies, false);
            }, stop);
            try
            {
                await read.WaitAsync(TimeSpan.FromSeconds(2), stop);
            }
            catch (TimeoutException)
            {
                // A sleeping drive can still answer. Show the local copies in the meantime.
                Show(copies, true);
            }
            var (pictures, away) = await read.WaitAsync(stop);
            Show(pictures, away);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception e)
        {
            Log.Error("recent captures", e);
            Show([], true);
        }

        void Show(List<RecentCapture> pictures, bool away)
        {
            if (stop.IsCancellationRequested) return;
            folderAway = away;
            captureRows = pictures.ConvertAll(p =>
            {
                var item = Engine.CaptureItem(p, stop);
                return (item, new MatchTarget(item.Title, [item.Subtitle!]));
            });
            Refresh(true);
        }
    }

    private void CaptureScrolled(object sender, ScrollChangedEventArgs e) => ShowCaptureIcons();

    /// One decoder, only the rows on screen and a little either side. A scroll or a new filter changes which
    /// one is next. A visited row keeps its own tile, never an entry in the launcher's general icon cache.
    private async void ShowCaptureIcons()
    {
        if (readingThumb || captureRead is null || captureRows is null || !IsShowing) return;
        var stop = captureRead.Token;
        readingThumb = true;
        try
        {
            while (!stop.IsCancellationRequested)
            {
                int first = Math.Max(0, (int)(scroll.VerticalOffset / Row.TwoLineHeight) - 2);
                int end = Math.Min(rows.Count, (int)((scroll.VerticalOffset + scroll.ViewportHeight) / Row.TwoLineHeight) + 3);
                int i = first;
                while (i < end && rows[i].Item?.Icon.Glyph != G.Camera) i++;
                if (i >= end || rows[i].Item is not { Data: RecentCapture picture } item) break;
                var thumb = await Task.Run(() => CaptureThumb(picture, stop));
                if (stop.IsCancellationRequested) return;
                // Like the capture card, include the start of a page rather than a blank middle.
                item.Icon = thumb is null ? IconSpec.Of(G.Info) : IconSpec.Swatch(new ImageBrush(thumb)
                {
                    Stretch = Stretch.UniformToFill,
                    AlignmentX = AlignmentX.Left,
                    AlignmentY = AlignmentY.Top,
                });
                rows.Find(r => r.Item == item)?.SetIcon(item.Icon);
            }
        }
        finally
        {
            if (!stop.IsCancellationRequested) readingThumb = false;
        }
    }

    /// At most (100 + 30) × 64 × 64 × 4 bytes of pixels. Keep no decoder, file handle or source profile with a tile.
    internal static BitmapSource? CaptureThumb(RecentCapture picture, CancellationToken stop)
    {
        const int side = 64;
        if (stop.IsCancellationRequested) return null;
        try
        {
            using var stream = picture.Open();
            var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
            if ((long)frame.PixelWidth * frame.PixelHeight > Ocr.OcrReaderProtocol.MaxPixels) return null;
            double scale = Math.Min(1, (double)side / Math.Max(frame.PixelWidth, frame.PixelHeight));
            int w = Math.Max(1, (int)(frame.PixelWidth * scale)), h = Math.Max(1, (int)(frame.PixelHeight * scale));
            if (stop.IsCancellationRequested) return null;
            stream.Position = 0;
            var small = new BitmapImage();
            small.BeginInit();
            small.CacheOption = BitmapCacheOption.OnLoad;
            small.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            small.DecodePixelWidth = w;
            small.DecodePixelHeight = h;
            small.StreamSource = stream;
            small.EndInit();
            var pixels = new byte[w * h * 4];
            new FormatConvertedBitmap(small, PixelFormats.Pbgra32, null, 0).CopyPixels(pixels, w * 4, 0);
            var result = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, pixels, w * 4);
            result.Freeze();
            return result;
        }
        catch (Exception) { return null; } // a missing picture or a codec that couldn't read it
    }

    internal static Ocr.ScreenRect CapturePlace(int width, int height)
    {
        var (work, _) = ScreenOf(CursorMonitor()) ?? default;
        return new((work.Left + work.Right - width) / 2, (work.Top + work.Bottom - height) / 2, width, height);
    }
}
