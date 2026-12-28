using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Bloom.Lab;

namespace Bloom.Ui;

/// A picture on the canvas: its own size, and its pixels about as wide as it is shown (one of a few widths, so a wheel
/// turn does not make them again), wider when it is zoomed into and narrower again when it is far away. A file's are
/// decoded in the background; one drawn here is drawn when nothing else is to be done. Lets go of the pixels when its
/// screen goes.
internal sealed class StudioPicture
{
    /// The widths the pixels are made at; past the last one the picture's own.
    private static readonly int[] Widths = [320, 640, 1280, 2560, 5120, 10240];

    private readonly Func<int, Task<BitmapSource?>> make;
    private int wanted, turn;
    private bool gone;

    public StudioPicture(string file)
    {
        File = file;
        make = width => Task.Run(() => PictureFiles.Load(file, width));
        (Width, Height) = PictureFiles.Size(file);
    }

    /// A picture `draw` draws as wide as it is asked, `width` × `height` pixels large.
    public StudioPicture(Func<int, BitmapSource?> draw, int width, int height)
    {
        var ui = Dispatcher.CurrentDispatcher;
        make = wide => ui.InvokeAsync(() => gone ? null : draw(wide), DispatcherPriority.Background).Task;
        (Width, Height) = (width, height);
    }

    /// The picture's own size in pixels; 0 when the file can't be read.
    public int Width { get; private set; }
    public int Height { get; private set; }

    public bool Readable => Width > 0 && Height > 0;

    /// The file it is read from; null for one drawn here.
    public string? File { get; }

    /// The pixels held now (null until the first ones are made).
    public BitmapSource? Source { get; private set; }

    /// Other pixels are held, or are to be asked for. On the UI thread.
    public event Action? Loaded;

    /// What is drawn is another drawing now, this large: the held one stays until it is drawn.
    public void Redraw(int width, int height)
    {
        (Width, Height) = (width, height);
        wanted = 0;
        Loaded?.Invoke();
    }

    /// The picture is shown `pixels` wide on the screen: the pixels for that are made when others are held.
    public void Need(double pixels)
    {
        if (!Readable || gone) return;
        int width = WidthFor(pixels, Width);
        // a little smaller than what is held stays; far smaller lets the large one go
        if (width == wanted || (width < wanted && width * 4 > wanted)) return;
        wanted = width;
        _ = Make(width);
    }

    /// How wide the pixels are made of a picture `own` pixels wide that is shown `pixels` wide: never narrower than shown.
    internal static int WidthFor(double pixels, int own)
    {
        foreach (int w in Widths)
            if (pixels <= w && w < own) return w;
        return own;
    }

    private async Task Make(int width)
    {
        int mine = ++turn;
        var made = await make(width);
        if (gone || mine != turn || made is null) return;
        Source = made;
        Loaded?.Invoke();
    }

    /// The pixels go until they are needed again.
    public void Rest()
    {
        wanted = 0;
        turn++;
        Source = null;
    }

    /// The pixels go; nothing is made any more.
    public void Let()
    {
        gone = true;
        Source = null;
    }

    /// The colour at a place on the picture (0–1 of each side) as "#RRGGBB"; null when none is held or it is see-through.
    public string? ColourAt(Point at)
    {
        if (Source is not { } s) return null;
        int x = Math.Clamp((int)(at.X * s.PixelWidth), 0, s.PixelWidth - 1), y = Math.Clamp((int)(at.Y * s.PixelHeight), 0, s.PixelHeight - 1);
        var one = new FormatConvertedBitmap(new CroppedBitmap(s, new Int32Rect(x, y, 1, 1)), System.Windows.Media.PixelFormats.Bgra32, null, 0);
        var px = new byte[4];
        one.CopyPixels(px, 4, 0);
        return px[3] == 0 ? null : $"#{px[2]:X2}{px[1]:X2}{px[0]:X2}";
    }

    /// "1600 × 2133".
    public string SizeText => Readable ? $"{Width} × {Height}" : "";
}
