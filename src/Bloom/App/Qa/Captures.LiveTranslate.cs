using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Native;
using Bloom.Ocr;

namespace Bloom.App;

/// `--qa-live <x,y,w,h> <dir>`: 실시간 번역 over an area of the real screen, as Bloom Lens opens it, with the engine set
/// (real calls). After `seconds` its reading stops and the overlay is let into screen captures, so the screen shows what
/// the person in front of it sees: screen.png (the area and its line as on the screen), overlay.png (what the overlay
/// draws by itself). The covers' log lines are in the data folder's log.txt. Then Bloom quits.
internal static partial class Captures
{
    public static async Task LiveTranslate(Host host, ScreenRect area, string dir, int seconds)
    {
        Directory.CreateDirectory(dir);
        try
        {
            if (ScreenGrab.Grab(area) is not { } px) throw new InvalidOperationException("the area could not be read");
            host.SetLensForQa(area, px);
            await host.LensDo("live");
            var tw = Application.Current.Windows.OfType<TranslateWindow>().First();
            await Task.Delay(TimeSpan.FromSeconds(seconds));
            tw.StopForQa();
            if (tw.OverlayForQa is { } ov)
            {
                Win32.SetWindowDisplayAffinity(new WindowInteropHelper(ov).Handle, 0);
                var panel = new WindowInteropHelper(tw).Handle;
                Win32.SetWindowDisplayAffinity(panel, 0);
                await Task.Delay(500);
                var b = ov.Bounds;
                void Shot(string name, ScreenRect? r = null)
                {
                    var at = r ?? b;
                    if (ScreenGrab.Grab(at) is { } shot) LivePng(BitmapSource.Create(at.Width, at.Height, 96, 96, PixelFormats.Bgra32, null, shot, at.Width * 4), Path.Combine(dir, name));
                }
                Shot("screen.png");
                // the area and the panel together, as the person in front of the screen sees them
                if (Win32.GetWindowRect(panel, out var p))
                {
                    int x0 = Math.Min(b.X, p.Left), y0 = Math.Min(b.Y, p.Top), x1 = Math.Max(b.X + b.Width, p.Right), y1 = Math.Max(b.Y + b.Height, p.Bottom);
                    Shot("full.png", new ScreenRect(x0, y0, x1 - x0, y1 - y0));
                }
                // the wheel turned over the area (as the raw input gives it): faded out at once, back once it rests
                tw.WheelForQa(new Win32.POINT { X = area.X + area.Width / 2, Y = area.Y + area.Height / 2 }, 120);
                await Task.Delay(300);
                Shot("wheel.png");
                await Task.Delay(1000);
                Shot("rested.png");
                var root = ov.Root;
                var rtb = new RenderTargetBitmap(Math.Max(1, (int)root.ActualWidth), Math.Max(1, (int)root.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                rtb.Render(root);
                LivePng(rtb, Path.Combine(dir, "overlay.png"));
            }
            File.WriteAllText(Path.Combine(dir, "live.txt"), tw.KnownForQa + "\ndone\n");
        }
        catch (Exception e)
        {
            File.WriteAllText(Path.Combine(dir, "live.txt"), e.ToString());
        }
        host.Quit();
    }

    private static void LivePng(BitmapSource picture, string file)
    {
        using var fs = File.Create(file);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(picture));
        enc.Save(fs);
    }
}
