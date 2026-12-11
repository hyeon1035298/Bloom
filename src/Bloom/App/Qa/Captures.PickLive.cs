using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Core;
using Bloom.Native;
using Bloom.Ocr;

namespace Bloom.App;

/// `--qa-pick <dir>`: the colour picker's overlays on the real monitors at their real scaling, a pick of several whose
/// tip the run moves in place of the mouse and the keys (neither is read, nothing takes the foreground). After each step
/// every monitor as the screen shows it (<step>-m<n>.png); in pick.txt each overlay's place and scale against its
/// monitor, the tip and the owner after each step, and the colours collected. Then Bloom quits.
internal static partial class Captures
{
    public static async Task PickLive(Host host, string dir)
    {
        Directory.CreateDirectory(dir);
        var log = new StringBuilder();
        try
        {
            var picked = await ColorPick.RunForQa(async qa =>
            {
                var mons = qa.Session.Monitors;
                await Task.Delay(600); // laid out and drawn
                for (int i = 0; i < mons.Count; i++)
                {
                    var w = qa.Overlays[i];
                    Win32.GetWindowRect(new WindowInteropHelper(w).Handle, out var r);
                    var dpi = VisualTreeHelper.GetDpi(w);
                    log.AppendLine($"monitor {i}: {mons[i].X},{mons[i].Y} {mons[i].Width}x{mons[i].Height}; overlay {r.Left},{r.Top} {r.Right - r.Left}x{r.Bottom - r.Top}, scale {dpi.DpiScaleX:0.##}");
                }
                async Task Shot(string name)
                {
                    await Task.Delay(350);
                    for (int i = 0; i < mons.Count; i++)
                        if (ScreenGrab.Grab(mons[i]) is { } px)
                            LivePng(BitmapSource.Create(mons[i].Width, mons[i].Height, 96, 96, PixelFormats.Bgra32, null, px, mons[i].Width * 4), Path.Combine(dir, $"{name}-m{i}.png"));
                    log.AppendLine($"{name}: tip {qa.Session.X},{qa.Session.Y} on monitor {qa.Session.Owner}, {qa.Session.Collected.Count} collected");
                }
                // the top monitor first, then the one under it where there is one
                var top = mons.OrderBy(m => m.Y).First();
                var below = mons.FirstOrDefault(m => m.Y == top.Y + top.Height && m.X < top.X + top.Width && top.X < m.X + m.Width);
                qa.Move(top.X + top.Width / 2, top.Y + top.Height / 2);
                await Shot("1-middle");
                qa.Move(top.X + top.Width - 20, top.Y + top.Height / 2);
                await Shot("2-right-edge");
                qa.Move(top.X + top.Width / 2, top.Y + top.Height - 15);
                await Shot("3-bottom-edge");
                qa.Nudge(0, 30); // an arrow key held past the bottom: onto the monitor below, where one meets it
                await Shot("4-across");
                if (below.Width > 0)
                {
                    qa.Move(below.X + 600, below.Y + 500);
                    qa.View(4, 5);
                    await Shot("5-closest-5px");
                    qa.View(2, 1);
                }
                foreach (var (x, y) in new[] { (top.X + 300, top.Y + 300), (top.X + 1300, top.Y + 800), (top.X + 2000, top.Y + 400) })
                {
                    qa.Move(x, y);
                    qa.Collect();
                }
                await Shot("6-collected");
                qa.Move(top.X + 4, top.Y + 4);
                await Shot("7-top-left");
            });
            log.AppendLine("collected " + string.Join(" ", picked.Select(ColorBook.Hex)));
            log.AppendLine("done");
        }
        catch (Exception e)
        {
            log.AppendLine(e.ToString());
        }
        File.WriteAllText(Path.Combine(dir, "pick.txt"), log.ToString());
        host.Quit();
    }
}
