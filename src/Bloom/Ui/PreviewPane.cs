using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The right half of the launcher in file search, clipboard history and the emoji view: what is chosen large (PreviewHead)
/// with its main step, what is in it, a few facts under that (FactRow) and its lesser steps right under them (QuietRow).
internal sealed class PreviewPane : Grid
{
    /// Between the head, what is in it, the facts and the steps.
    private const double Part = 20;

    private readonly ContentControl head = new() { Focusable = false };
    private readonly SmoothBorder media = new() { Role = () => Radii.Raised, ClipToBounds = true };
    private readonly ContentControl title = new() { Focusable = false }; // over the rows of a folder
    private readonly FactRow facts = new();
    private readonly ScrollViewer factScroll, scroll; // the facts' own; the one around `body`
    private readonly PreviewBody body;
    private readonly QuietRow steps = new();
    private int ownFacts; // where a picture's or a video's own facts go among the others: after the file's size, else last
    private bool sizeKnown; // … and whether its width and height are among them already
    private MediaElement? player;
    private int version;
    private readonly DispatcherTimer start = new() { Interval = TimeSpan.FromMilliseconds(220) };
    private Action? pending;

    /// The head's button was pressed: the chosen row runs, as Enter runs it.
    public Action? Primary;

    /// One of the quiet buttons under the facts was pressed (ResultItem.Steps).
    public Action<ActionItem>? Step;

    /// Something in the chosen folder was clicked, or clicked with the right button.
    public Action<ResultItem>? Pressed, MenuAsked;

    public PreviewPane()
    {
        for (int i = 0; i < 3; i++) RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Children.Add(head);
        factScroll = Scroller(facts);
        var large = new DockPanel();
        DockPanel.SetDock(title, Dock.Top);
        large.Children.Add(title);
        large.Children.Add(media);
        body = new PreviewBody(large, factScroll);
        scroll = Scroller(body);
        LayOut();
        scroll.PreviewMouseWheel += WheelOn;
        SetRow(scroll, 1);
        Children.Add(scroll);
        SetRow(steps, 2);
        Children.Add(steps);
        // the heavy part (decode, player) waits until the selection rests a moment
        start.Tick += (_, _) =>
        {
            start.Stop();
            var p = pending;
            pending = null;
            p?.Invoke();
        };
    }

    /// The margins of the style shown.
    public void LayOut()
    {
        double side = LauncherSpace.Side;
        Margin = LauncherSpace.PreviewPad;
        body.Margin = new Thickness(side, 0, side, 0);
        scroll.Margin = new Thickness(-side, 0, -side, 0); // to the pane's edges, so its thumb stands clear of the picture
    }

    private static ScrollViewer Scroller(UIElement content) => new()
    {
        Content = content,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        Focusable = false,
        Template = Launcher.ThinScroll(),
    };

    /// The head and the buttons keep their height whatever the pane's is. The body has up to the rest, a picture all of it,
    /// and scrolls past that; the buttons stand right under it.
    protected override Size MeasureOverride(Size constraint)
    {
        var free = new Size(constraint.Width, double.PositiveInfinity);
        head.Measure(free);
        steps.Measure(free);
        double room = Math.Max(0, Math.Floor(constraint.Height - head.DesiredSize.Height - steps.DesiredSize.Height));
        if (body.Height > room) body.Height = room; // kept from the last one while this one is read
        body.Room = scroll.MaxHeight = room;
        scroll.MinHeight = body.Takes == PreviewBody.Tall.Fill && double.IsNaN(body.Height) ? room : 0;
        return base.MeasureOverride(constraint);
    }

    /// A text and the facts scroll in their own place, and would keep the wheel at their end too: from there it moves the body.
    private void WheelOn(object sender, MouseWheelEventArgs e)
    {
        if (Launcher.Up(e.OriginalSource as DependencyObject).TakeWhile(x => x != scroll).OfType<ScrollViewer>().FirstOrDefault() is not { } inner) return;
        if (e.Delta > 0 ? inner.VerticalOffset > 0 : inner.VerticalOffset < inner.ScrollableHeight) return;
        e.Handled = true;
        scroll.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
    }

    /// `d` is what the pane shows of `item`; without it only the head, while it is still being read. null for both clears
    /// the pane. Any video stops.
    public void Show(Detail? d, ResultItem? item) => Show(d, item, null);

    /// The kinds of files whose last one had a picture of its own from the shell though the preview reads none of them (a
    /// document's first page, a song's cover): the next one's place is laid out for a picture from the start.
    private static readonly HashSet<string> Pictured = new(StringComparer.OrdinalIgnoreCase);

    /// `large`: what the shell has of the file already (Icons.Large); null: it is asked.
    private void Show(Detail? d, ResultItem? item, ImageSource? large)
    {
        int v = ++version;
        start.Stop();
        pending = null;
        StopPlayer();
        // as tall as the last one while it is read, so the buttons under it move once and not twice
        body.Height = d is null && item is not null && body.ActualHeight > 0 ? body.ActualHeight : double.NaN;
        media.Child = null;
        title.Content = null;
        scroll.ScrollToTop();
        facts.Children.Clear();
        media.Visibility = Visibility.Visible;
        media.Margin = new Thickness(0, Part, 0, 0);
        media.Background = d is null ? Brushes.Transparent : Theme.P.Pane;
        media.BorderThickness = new Thickness(0);
        var primary = item?.Run is null || item.PrimaryLabel.Length == 0 ? null : ActionButton.Primary(item.PrimaryLabel, "Enter", () => Primary?.Invoke());
        head.Content = item is null ? null
            : new PreviewHead(d?.Symbol is null ? HeadIcon(item) : null, d?.Title ?? item.Title, d is null ? " " : d.About ?? item.Subtitle, // a line's room kept while it is read
                primary);
        string kind = System.IO.Path.GetExtension(d?.Shell) ?? "";
        bool plain = d?.Plain is not null && !Pictured.Contains(kind);
        bool folder = d is { Folder: true, Shell: not null }, written = d is { Text: not null, Image: null, Video: null };
        body.Takes = plain || folder ? PreviewBody.Tall.Whole : written ? PreviewBody.Tall.Own : PreviewBody.Tall.Fill;
        bool about = !plain && d is { Meta.Count: > 0 };
        factScroll.Margin = new Thickness(0, about ? Part : 0, 0, 0);
        steps.Show(item?.Steps?.Invoke(), act => Step?.Invoke(act));
        steps.Margin = new Thickness(0, steps.Children.Count == 0 ? 0 : plain ? ResultPane.UnderCard : Part, 0, 0);
        InvalidateMeasure(); // the body's height is given here, also where the head and the steps stay as tall as they were
        if (d is null) return;
        if (plain)
        {
            var file = new PlainFile(d);
            media.Child = file;
            void Shown(ImageSource? src)
            {
                if (v != version || src is null) return;
                if (!HasPicture(src))
                {
                    file.Icon = src;
                    return;
                }
                Pictured.Add(kind);
                Show(d, item, src);
            }
            if (large is not null) Shown(large);
            else Icons.Large(d.Shell!, LargePixels, d.ShellIcon, Shown);
            return;
        }
        foreach (var (label, value) in d.Meta) facts.Add(label, value);
        ownFacts = d.Meta.FindIndex(m => m.label == Tr("크기", "Size")) is >= 0 and var size ? size + 1 : d.Meta.Count;
        sizeKnown = d.Meta.Exists(m => m.label == Tr("해상도", "Dimensions"));

        // the big one
        if (folder)
        {
            if (d.Inside is not { Items.Count: > 0 } inside)
            {
                media.Visibility = Visibility.Collapsed; // nothing in it to show
                return;
            }
            title.Content = Section2.Header(inside.Title ?? "", inside.Note);
            ((FrameworkElement)title.Content).Margin = new Thickness(0, ResultPane.HeaderAbove, 0, LauncherSpace.HeadBelow);
            media.Background = null;
            media.Margin = new Thickness(0);
            media.Child = new RowsCard(inside.Items, i => Pressed?.Invoke(i), i => MenuAsked?.Invoke(i));
            return;
        }
        if (written)
        {
            string text = d.Text!.Length > MostText ? d.Text[..MostText] + "…" : d.Text;
            bool code = TextCard.IsCode(text, d.Code);
            media.Background = TextCard.Ground(code);
            var words = TextCard.Words(text, code);
            words.Margin = TextCard.Pad;
            media.Child = Scroller(words);
            return;
        }
        media.BorderBrush = Theme.P.CardLine;
        media.BorderThickness = new Thickness(1);
        if (d.Fill is { } fill)
        {
            media.Background = fill;
            return;
        }
        if (d.Symbol is { } symbol)
        {
            media.Child = new BigSymbol(symbol, d.SymbolIsEmoji);
            return;
        }
        var stage = new Grid();
        media.Child = stage;
        // first the shell's thumbnail (instant when cached), then the real picture or the player over it
        if (d.Shell is { } shell)
        {
            var img = Fit(null);
            stage.Children.Add(img);
            void Shown(ImageSource? src)
            {
                if (v != version || src is null) return;
                if (d.Plain is not null && !HasPicture(src))
                {
                    Pictured.Remove(kind);
                    Show(d, item, src);
                    return;
                }
                img.Source = src;
                // an icon (not a thumbnail) stays small in the middle
                if (src.Width <= 64 || (d.Image is null && d.Video is null && !IsThumbnailShaped(src))) img.MaxWidth = img.MaxHeight = 96;
            }
            if (large is not null) Shown(large);
            else Icons.Large(shell, LargePixels, d.ShellIcon, Shown);
        }
        else if (d.Icon is { } icon)
        {
            var tile = Icons.Build(icon, 64);
            tile.HorizontalAlignment = HorizontalAlignment.Center;
            tile.VerticalAlignment = VerticalAlignment.Center;
            stage.Children.Add(tile);
        }
        if (d.Image is { } pic)
        {
            pending = () => LoadPicture(pic, stage, v, item?.Data as RecentCapture);
            start.Start();
        }
        else if (d.Video is { } video)
        {
            pending = () => Play(video, stage, v);
            start.Start();
        }
    }

    /// The head's icon on its tile.
    private static FrameworkElement HeadIcon(ResultItem item) => Icons.OnTile(item.Icon, Icons.HeadTile);

    private static bool IsThumbnailShaped(ImageSource src) => src.Width >= LeastThumbnail && Math.Abs(src.Width - src.Height) > 2;

    /// The pixels the shell is asked for, and the least side of what can be a thumbnail.
    private const int LargePixels = 256, LeastThumbnail = 128;

    /// Whether what the shell has of a file is a picture of what is in it and not its icon: its shape says so, or it is a
    /// square filled to its corners (a song's cover), which icons leave open.
    private static bool HasPicture(ImageSource src)
    {
        if (IsThumbnailShaped(src)) return true;
        if (src is not BitmapSource { PixelWidth: >= LeastThumbnail, Format.BitsPerPixel: 32 } bitmap) return false;
        byte[] corner = new byte[4]; // blue, green, red, alpha
        bitmap.CopyPixels(new Int32Rect(0, 0, 1, 1), corner, 4, 0);
        return corner[3] == byte.MaxValue;
    }

    private static Image Fit(ImageSource? src)
    {
        var img = new Image { Source = src, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8) };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        return img;
    }

    /// The most of a text the pane shows.
    private const int MostText = 8000;

    /// The preview's picture is decoded this wide at most (the pane is about a third of that: sharp on any scaling) and
    /// no taller than MaxDecodeSide: a long screenshot decoded 900 wide was tens of megabytes.
    internal const int MaxDecodeWidth = 900, MaxDecodeSide = 1800;

    /// The width to decode a `width` × `height` picture at: its own when that is less than MaxDecodeWidth (a small icon
    /// is not blown up into a 900-pixel bitmap), less still when its height would pass MaxDecodeSide; MaxDecodeWidth
    /// when its header gave no size.
    internal static int DecodeWidth(int width, int height)
    {
        if (width <= 0 || height <= 0) return MaxDecodeWidth;
        int w = Math.Min(width, MaxDecodeWidth);
        if ((long)height * w > (long)MaxDecodeSide * width) w = (int)Math.Max(1, (long)MaxDecodeSide * width / height);
        return w;
    }

    /// The picture at `path` decoded for the pane (DecodeWidth) and its own size in pixels; no picture and 0 × 0 for a
    /// file that is none or is gone. The size is read first, from the header, through a stream closed again here: a
    /// decoder made from the path keeps the file open until some GC.
    internal static (BitmapSource? picture, int width, int height) Decode(string path, RecentCapture? capture = null)
    {
        try
        {
            using var verified = capture?.Open();
            int w, h;
            using (var head = verified is null ? System.IO.File.OpenRead(path) : null)
            {
                var frame = BitmapDecoder.Create(verified ?? head!, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
                (w, h) = (frame.PixelWidth, frame.PixelHeight);
            }
            var b = new BitmapImage();
            b.BeginInit();
            b.CacheOption = BitmapCacheOption.OnLoad;
            b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            b.DecodePixelWidth = DecodeWidth(w, h);
            if (verified is null)
            {
                b.CreateOptions |= BitmapCreateOptions.IgnoreImageCache; // read the path again, not WPF's cached decode
                b.UriSource = new Uri(path);
            }
            else
            {
                verified.Position = 0;
                b.StreamSource = verified;
            }
            b.EndInit();
            b.Freeze();
            return (b, w, h);
        }
        catch
        {
            return (null, 0, 0);
        }
    }

    private async void LoadPicture(string path, Grid stage, int v, RecentCapture? capture)
    {
        var (bmp, w, h) = await Task.Run(() => Decode(path, capture));
        if (v != version || bmp is null) return;
        var img = Fit(bmp);
        if (w > 0 && h > 0)
        {
            // drawn as large as when every picture was decoded MaxDecodeWidth wide: that bitmap's own size at most, and a
            // picture smaller than that no larger than its pixels (never blown up)
            double dpiX = bmp.DpiX > 0 ? bmp.DpiX : 96, dpiY = bmp.DpiY > 0 ? bmp.DpiY : 96;
            double wide = MaxDecodeWidth * 96 / dpiX, tall = (double)h * MaxDecodeWidth / w * 96 / dpiY;
            img.StretchDirection = StretchDirection.Both;
            img.MaxWidth = w < MaxDecodeWidth ? Math.Min(w, wide) : wide;
            img.MaxHeight = w < MaxDecodeWidth ? Math.Min(h, tall) : tall;
        }
        stage.Children.Clear();
        stage.Children.Add(img);
        if (w > 0 && !sizeKnown) facts.Insert(ownFacts, Tr("해상도", "Dimensions"), $"{w} × {h}");
    }

    private async void Play(string path, Grid stage, int v)
    {
        if (v != version) return;
        await Native.WpfGpu.ForVideo();
        if (v != version) return;
        var p = new MediaElement
        {
            LoadedBehavior = MediaState.Manual,
            UnloadedBehavior = MediaState.Close,
            IsMuted = true,
            Stretch = Stretch.Uniform,
            ScrubbingEnabled = false,
            Cursor = Cursors.Hand,
            ToolTip = Tr("소리 없이 미리 보기, 클릭하면 멈춥니다", "Muted preview, click to pause"),
        };
        bool paused = false;
        p.MediaOpened += (_, _) =>
        {
            if (v != version) return;
            if (p.NaturalDuration.HasTimeSpan)
            {
                var t = p.NaturalDuration.TimeSpan;
                facts.Insert(ownFacts, Tr("길이", "Length"), t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss"));
            }
            if (p.NaturalVideoWidth > 0) facts.Insert(ownFacts, Tr("해상도", "Dimensions"), $"{p.NaturalVideoWidth} × {p.NaturalVideoHeight}");
            // the thumbnail underneath goes once real frames come
            if (stage.Children.Count > 1) stage.Children.RemoveAt(0);
        };
        p.MediaEnded += (_, _) =>
        {
            p.Position = TimeSpan.Zero;
            p.Play();
        };
        p.MediaFailed += (_, e) => Log.Write("preview video: " + e.ErrorException?.Message);
        p.MouseLeftButtonUp += (_, e) =>
        {
            if (paused) p.Play();
            else p.Pause();
            paused = !paused;
            e.Handled = true;
        };
        player = p;
        stage.Children.Add(p);
        p.Source = new Uri(path);
        p.Play();
    }

    private void StopPlayer()
    {
        if (player is null) return;
        try
        {
            player.Stop();
            player.Close();
        }
        catch
        {
            /* already gone */
        }
        player = null;
    }
}
