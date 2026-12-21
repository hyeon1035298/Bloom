using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Bloom.Board.Core;
using Bloom.Core;

namespace Bloom.Ui.Board;

/// The board's pictures decoded at the size they are seen (256, 512, 1024, 2048 px wide or whole), off the UI thread,
/// frozen, and kept most recently used first up to a byte budget. A picture seen at 512 px or less is read from its
/// thumbs\<hash>_512.png when there is one (and that thumbnail is written the first time a larger asset is read at 512).
internal sealed class BoardLodCache : IBoardImageProvider, IDisposable
{
    /// The thumbnail width kept in thumbs\.
    public const int ThumbWidth = 512;

    /// A bucket of 0 is the picture at its own size.
    private const int FullBucket = 0;

    private static readonly int[] Buckets = [256, 512, 1024, 2048];

    private readonly object gate = new();
    private readonly long maxBytes;
    private readonly Dispatcher dispatcher;
    private readonly CancellationTokenSource lifetime = new();
    private readonly Dictionary<string, LinkedListNode<Entry>> entries = new(StringComparer.Ordinal);
    private readonly LinkedList<Entry> recent = new();
    private readonly Dictionary<string, List<Action>> waiting = new(StringComparer.Ordinal);
    private readonly HashSet<string> failed = new(StringComparer.Ordinal);
    private long usedBytes;
    private bool disposed;

    /// Made on the UI thread: the decoded callbacks run on its dispatcher.
    public BoardLodCache(long maxBytes = 128L * 1024 * 1024)
    {
        this.maxBytes = Math.Max(8L * 1024 * 1024, maxBytes);
        dispatcher = Dispatcher.CurrentDispatcher;
    }

    /// Bytes the decoded pictures hold now (4 per pixel).
    public long UsedBytes
    {
        get
        {
            lock (gate) return usedBytes;
        }
    }

    /// The width bucket for a wanted width: the smallest of 256, 512, 1024, 2048 that covers it; 0 (whole) above that.
    public static int BucketFor(int desiredPixelWidth)
    {
        foreach (int bucket in Buckets)
            if (desiredPixelWidth <= bucket) return bucket;
        return FullBucket;
    }

    /// The picture at the bucket `desiredPixelWidth` falls in when it is decoded already; otherwise a decode starts in the
    /// background (`onDecoded` runs on the UI thread once it is ready) and the nearest size already decoded comes back in
    /// the meantime, or null.
    public ImageSource? GetImage(string boardDir, string assetHash, string extension, int desiredPixelWidth, Action onDecoded)
    {
        if (string.IsNullOrEmpty(boardDir) || !BoardAssets.IsSha256(assetHash)) return null;
        int bucket = BucketFor(Math.Max(1, desiredPixelWidth));
        string key = Key(boardDir, assetHash, bucket);
        lock (gate)
        {
            if (disposed) return null;
            if (entries.TryGetValue(key, out var hit))
            {
                Touch(hit);
                return hit.Value.Image;
            }
            ImageSource? stand = NearestLocked(boardDir, assetHash, bucket);
            if (failed.Contains(key)) return stand;
            if (waiting.TryGetValue(key, out var callbacks))
            {
                if (onDecoded is not null && !callbacks.Contains(onDecoded)) callbacks.Add(onDecoded);
                return stand;
            }
            var list = new List<Action>();
            if (onDecoded is not null) list.Add(onDecoded);
            waiting[key] = list;
            var token = lifetime.Token;
            _ = Task.Run(() => DecodeInBackground(key, boardDir, assetHash, extension, bucket, token), token);
            return stand;
        }
    }

    /// The picture decoded now on the calling thread when it is not kept yet (the frame export, which cannot wait for
    /// a redraw). Null when it cannot be read.
    public ImageSource? GetImageNow(string boardDir, string assetHash, string extension, int desiredPixelWidth)
    {
        if (string.IsNullOrEmpty(boardDir) || !BoardAssets.IsSha256(assetHash)) return null;
        int bucket = BucketFor(Math.Max(1, desiredPixelWidth));
        string key = Key(boardDir, assetHash, bucket);
        lock (gate)
        {
            if (disposed) return null;
            if (entries.TryGetValue(key, out var hit))
            {
                Touch(hit);
                return hit.Value.Image;
            }
        }
        BitmapSource? image = Decode(boardDir, assetHash, extension, bucket).Image;
        if (image is null) return null;
        lock (gate)
        {
            if (!disposed) StoreLocked(key, image);
        }
        return image;
    }

    /// Every decoded picture let go (a board closed, the memory wanted back).
    public void Clear()
    {
        lock (gate)
        {
            entries.Clear();
            recent.Clear();
            failed.Clear();
            usedBytes = 0;
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            entries.Clear();
            recent.Clear();
            waiting.Clear();
            failed.Clear();
            usedBytes = 0;
        }
        // A closed board needs neither the queued decodes nor the pictures awaiting a UI callback.
        lifetime.Cancel();
        lifetime.Dispose();
    }

    private void DecodeInBackground(string key, string boardDir, string assetHash, string extension, int bucket, CancellationToken token)
    {
        var (image, broken) = Decode(boardDir, assetHash, extension, bucket);
        if (!token.IsCancellationRequested)
            _ = dispatcher.InvokeAsync(() => Arrived(key, image, broken), DispatcherPriority.Background, token);
    }

    /// On the UI thread: the decode is kept and everyone who waited for it hears of it. Only a broken file is not tried
    /// again; one not on disk yet (a guest's picture still arriving) is looked for on the next draw.
    private void Arrived(string key, BitmapSource? image, bool broken)
    {
        List<Action>? callbacks;
        lock (gate)
        {
            if (disposed) return;
            waiting.Remove(key, out callbacks);
            if (image is not null) StoreLocked(key, image);
            else if (broken) failed.Add(key);
        }
        if (image is null || callbacks is null) return;
        foreach (var callback in callbacks)
        {
            try
            {
                callback();
            }
            catch (Exception e)
            {
                Log.Error("board picture redraw", e);
            }
        }
    }

    private void StoreLocked(string key, BitmapSource image)
    {
        long bytes = Math.Max(1L, (long)image.PixelWidth * image.PixelHeight * 4);
        if (entries.Remove(key, out var old))
        {
            recent.Remove(old);
            usedBytes -= old.Value.Bytes;
        }
        entries[key] = recent.AddFirst(new Entry(key, image, bytes));
        usedBytes += bytes;
        // the newest one stays even when it alone is over the budget
        while (usedBytes > maxBytes && recent.Last is { } last && last != recent.First)
        {
            recent.RemoveLast();
            entries.Remove(last.Value.Key);
            usedBytes -= last.Value.Bytes;
        }
    }

    private void Touch(LinkedListNode<Entry> node)
    {
        if (node == recent.First) return;
        recent.Remove(node);
        recent.AddFirst(node);
    }

    /// A size of the same picture already decoded, the closest larger one first, to draw until the wanted one is ready.
    private ImageSource? NearestLocked(string boardDir, string assetHash, int bucket)
    {
        int index = bucket == FullBucket ? Buckets.Length : Array.IndexOf(Buckets, bucket);
        for (int i = index + 1; i <= Buckets.Length; i++)
            if (entries.TryGetValue(Key(boardDir, assetHash, i == Buckets.Length ? FullBucket : Buckets[i]), out var larger)) return larger.Value.Image;
        for (int i = index - 1; i >= 0; i--)
            if (entries.TryGetValue(Key(boardDir, assetHash, Buckets[i]), out var smaller)) return smaller.Value.Image;
        return null;
    }

    private static string Key(string boardDir, string assetHash, int bucket) =>
        boardDir + "|" + assetHash + "|" + bucket.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// Reads the picture no wider than the bucket (never wider than it is). No image when it cannot be read; `Broken`
    /// when the file is there and is not a picture, as against missing or held by someone else for now.
    private static (BitmapSource? Image, bool Broken) Decode(string boardDir, string assetHash, string extension, int bucket)
    {
        try
        {
            if (bucket != FullBucket && bucket <= ThumbWidth)
            {
                string thumb = BoardAssets.ThumbPath(boardDir, assetHash, ThumbWidth);
                if (File.Exists(thumb) && Load(thumb, bucket < ThumbWidth ? bucket : 0) is { } fromThumb) return (fromThumb, false);
            }
            string asset = BoardAssets.AssetPath(boardDir, assetHash, extension);
            if (!File.Exists(asset)) return (null, false);
            int width = PixelWidth(asset);
            int decodeWidth = bucket != FullBucket && width > bucket ? bucket : 0;
            BitmapSource? image = Load(asset, decodeWidth);
            if (image is not null && bucket == ThumbWidth && decodeWidth == ThumbWidth) TryWriteThumb(boardDir, assetHash, image);
            return (image, image is null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("board picture", e);
            return (null, false);
        }
        catch (Exception e) when (e is NotSupportedException or InvalidOperationException or FileFormatException or UriFormatException
            or ArgumentException or OverflowException or System.Runtime.InteropServices.COMException)
        {
            Log.Error("board picture", e);
            return (null, true);
        }
    }

    private static BitmapSource? Load(string path, int decodeWidth)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.CreateOptions = BitmapCreateOptions.IgnoreImageCache | BitmapCreateOptions.IgnoreColorProfile;
        if (decodeWidth > 0) image.DecodePixelWidth = decodeWidth;
        image.UriSource = new Uri(path);
        image.EndInit();
        image.Freeze();
        return image.PixelWidth > 0 && image.PixelHeight > 0 ? image : null;
    }

    /// The picture's pixel width from its header, without decoding it; 0 when it cannot be read.
    private static int PixelWidth(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
        return frame.PixelWidth;
    }

    /// thumbs\<hash>_512.png from a decode at 512 (made again whenever it is missing, never shared).
    private static void TryWriteThumb(string boardDir, string assetHash, BitmapSource image)
    {
        string thumb = BoardAssets.ThumbPath(boardDir, assetHash, ThumbWidth);
        if (File.Exists(thumb)) return;
        string staging = thumb + "." + Guid.NewGuid().ToString("N") + ".partial";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(thumb)!);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using (var stream = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                encoder.Save(stream);
            if (File.Exists(thumb)) File.Delete(staging);
            else File.Move(staging, thumb);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException)
        {
            Log.Error("board thumbnail", e);
            try
            {
                if (File.Exists(staging)) File.Delete(staging);
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
                // left as a .partial: nothing reads those
            }
        }
    }

    private sealed record Entry(string Key, BitmapSource Image, long Bytes);
}
