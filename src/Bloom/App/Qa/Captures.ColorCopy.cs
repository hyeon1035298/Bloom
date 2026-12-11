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

/// `--qa-set colorcopy`: 설정 › 도구 › 컬러 피커 with each 색을 찍은 뒤 choice, the colour view and its Ctrl+K, the corner
/// card of HEX 복사하고 닫기, and colorcopy.txt: what each copy gives in each HEX style. The clipboard is left alone: the
/// copies go to the log.
internal static partial class Captures
{
    private static async Task ColorCopyScreens(Host host, Launcher w, string dir)
    {
        Theme.Apply("dark");
        var s = Settings.Current;
        var log = new StringBuilder();
        var prior = Launch.SetClipboard;
        object? put = null;
        Launch.SetClipboard = d => put = d;
        try
        {
            foreach (string after in new[] { ColorCodes.OpenAfterPick, ColorCodes.CopyAfterPick })
            {
                s.ColorAfterPick = after;
                var sw = new SettingsWindow(host) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false };
                sw.Show();
                sw.Filter(Tr("컬러 피커", "Color Picker"));
                await Task.Delay(400);
                await sw.Dispatcher.InvokeAsync(() => sw.Capture(Path.Combine(dir, $"dark-c1-settings-{after}.png")), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                sw.Close();
            }
            s.ColorAfterPick = ColorCodes.OpenAfterPick;
            s.ColorHexStyle = ColorCodes.HexUpper;
            await Shot(w, dir, "dark-c2-color", Mode.Color, "#E05A8A", 700);
            w.OpenActions();
            await Snap(w, dir, "dark-c3-actions");
            w.CloseActionsForQa();

            foreach (string style in new[] { ColorCodes.HexUpper, ColorCodes.HexLower, ColorCodes.HexBare })
            {
                s.ColorHexStyle = style;
                log.AppendLine($"[{style}]");
                var items = host.Engine.ColorView("#E05A8A").SelectMany(x => x.Items).ToList();
                var hex = items.First(i => i.Id == "color:hex:#E05A8A");
                hex.Run?.Invoke();
                log.AppendLine($"  colour view Enter: {put}");
                foreach (var a in hex.MoreActions?.Invoke() ?? new())
                    if (!a.StayOpen)
                    {
                        a.Run();
                        log.AppendLine($"  Ctrl+K {a.Title}: {put}");
                    }
                var grad = items.First(i => i.Id.StartsWith("grad:", System.StringComparison.Ordinal));
                grad.Run?.Invoke();
                log.AppendLine($"  gradient Enter: {put}");
                grad.MoreActions?.Invoke()[0].Run();
                log.AppendLine($"  gradient codes only: {put}");
                log.AppendLine($"  palette HEX list: {ColorCodes.HexList(new[] { Color.FromRgb(0xE0, 0x5A, 0x8A), Color.FromRgb(0x2E, 0x3A, 0x59) }).Replace("\n", " / ", System.StringComparison.Ordinal)}");
                log.AppendLine($"  palette CSS variables: {ColorCodes.CssVariables(new[] { Color.FromRgb(0xE0, 0x5A, 0x8A) })}");
            }

            // HEX 복사하고 닫기 as a pick ends it: the card off screen and silent
            Notices.Quiet = true;
            Notices.QaResults = new();
            s.ColorAfterPick = ColorCodes.CopyAfterPick;
            s.ColorHexStyle = ColorCodes.HexBare;
            Host.CopyPicked(Color.FromRgb(0x3A, 0x7B, 0xD5));
            log.AppendLine("[after pick, copy and close, without #]");
            log.AppendLine($"  clipboard: {put} · recent first: {ColorBook.Current.Recent.FirstOrDefault()} · card: {string.Join(" / ", Notices.QaResults)}");
            await Task.Delay(500);
            Notices.CaptureForQa(Path.Combine(dir, "dark-c4-card.png"));
        }
        finally
        {
            Launch.SetClipboard = prior;
            Notices.QaResults = null;
            s.ColorAfterPick = ColorCodes.OpenAfterPick;
            s.ColorHexStyle = ColorCodes.HexUpper;
            File.WriteAllText(Path.Combine(dir, "colorcopy.txt"), log.ToString());
        }
    }
}
