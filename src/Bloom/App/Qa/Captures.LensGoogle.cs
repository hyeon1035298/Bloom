using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// lens-google: Bloom Lens › 구글 이미지 검색 on a drawn flag (white, a red disc; nothing of the screen) through the real
/// action: the page it writes is opened in Google Chrome when it is installed (else the browser links open in) with a
/// profile of the run's own, on the upper screen, with a debugging port (9333) to capture the result from. Sends the
/// drawing to Google. lens-google.txt: the search pages found at start (the start removes them), the browser and its
/// arguments, the page and its size.
internal static partial class Captures
{
    private const int LensGooglePort = 9333;

    private static async Task LensGoogleScreens(Host host, Launcher w, string dir)
    {
        var log = new StringBuilder();
        log.AppendLine("pages at start: " + (Directory.Exists(Host.LensDir) ? Directory.EnumerateFiles(Host.LensDir, "google-*.html").Count() : 0));
        const int W = 480, H = 320;
        var flag = Drawn(dir, "lens-google.png", W, H, dc =>
        {
            dc.DrawRectangle(Fill(0xFFFFFF), null, new Rect(0, 0, W, H));
            dc.DrawEllipse(Fill(0xBC002D), null, new Point(W / 2.0, H / 2.0), H * 0.3, H * 0.3);
        });
        host.SetLensForQa(new Ocr.ScreenRect(-32000, -32000, flag.w, flag.h), flag.px);
        log.AppendLine("http links open in: " + Native.Win32.AssocExecutable("http"));
        if (Browser.Web.Installed.FirstOrDefault(b => b.Exe.EndsWith(@"\chrome.exe", StringComparison.OrdinalIgnoreCase)) is { } chrome)
            Settings.Current.WebBrowser = chrome.Key;
        log.AppendLine("picked: " + (Browser.Web.Picked?.Name ?? "Windows default"));
        string profile = Path.Combine(dir, "browser-profile");
        string? opened = null;
        Browser.Web.StartBrowser = (exe, args) =>
        {
            opened = args;
            log.AppendLine("browser: " + exe).AppendLine("arguments: " + args);
            return Launch.Start(exe, $"--user-data-dir=\"{profile}\" --no-first-run --no-default-browser-check --window-position=100,-1300 --window-size=1280,1150 --remote-debugging-port={LensGooglePort} " + args);
        };
        await host.LensDo("google");
        foreach (string page in Directory.EnumerateFiles(Host.LensDir, "google-*.html"))
            log.AppendLine($"page: {page} ({new FileInfo(page).Length} bytes, picture {new FileInfo(host.LastLens!.Png).Length} bytes)");
        log.AppendLine("opened: " + (opened ?? "nothing"));
        await File.WriteAllTextAsync(Path.Combine(dir, "lens-google.txt"), log.ToString());
    }
}
