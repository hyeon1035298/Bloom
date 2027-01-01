using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Core;
using Bloom.Native;
using Bloom.Ocr;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-glass <png>` with BLOOM_QA_GLASS_WINDOWS=launcher: the launcher alone on its real glass in 글래스 (or in the style
/// BLOOM_QA_GLASS_STYLE names), never activated and up for a few seconds: the home, a search, the quick AI
/// and its earlier conversations open, dark and light; a search in each theme over the backdrop its words read worst on
/// (white, black).
internal static partial class Captures
{
    /// BLOOM_QA_GLASS_BACK as a picture behind the windows, `{theme}` in its path being dark or light; null when it names
    /// none.
    private static ImageBrush? BackPicture(string theme)
    {
        string? path = Environment.GetEnvironmentVariable("BLOOM_QA_GLASS_BACK")?.Replace("{theme}", theme);
        return File.Exists(path) ? new ImageBrush(new BitmapImage(new Uri(path))) { Stretch = Stretch.UniformToFill } : null;
    }

    /// The backdrop is what the monitor shows round the tested windows: with another program's window over it, a grab
    /// would be of that one.
    private static bool Covers(Window backdrop, Win32.RECT monitor) =>
        WindowFromPoint(new Win32.POINT { X = monitor.Left + 1, Y = monitor.Top + 1 }) == new WindowInteropHelper(backdrop).Handle;

    private static async Task GlassLauncher(Host host, string file, int display, Window backdrop, Win32.RECT monitor)
    {
        var w = host.Window;
        w.ShowActivated = false;
        var talk = LogThread("qa-glass");
        host.Chats.Threads.Insert(0, talk);
        var past = QuickPast();
        host.Chats.Threads.AddRange(past);
        string Out(string name) => file.Replace(".png", $"-{name}.png");
        void Shot(string name)
        {
            if (Covers(backdrop, monitor)) Grab(w.Handle, Out(name), monitor);
        }
        try
        {
            SettingEffects.UiStyle(GlassStyle);
            foreach (string theme in new[] { "dark", "light" })
            {
                Theme.Apply(theme);
                if (BackPicture(theme) is { } picture) backdrop.Background = picture;
                w.Go(Mode.Root, "");
                w.Place(display);
                w.Show();
                Quiet(w.Handle);
                await Task.Delay(900);
                Shot($"{theme}-home");
                w.Go(Mode.Root, "메모");
                await Task.Delay(700);
                Shot($"{theme}-search");
                w.ShowChat(talk);
                await Task.Delay(700);
                Shot($"{theme}-chat");
                w.PastForQa(true, 1);
                await Task.Delay(700);
                Shot($"{theme}-past");
                w.PastForQa(false);
                // what opens over an empty conversation reaches above everything the view has
                w.ShowChat(host.Chats.New());
                w.PastForQa(true, 1);
                await Task.Delay(700);
                Shot($"{theme}-empty-past");
                w.PastForQa(false);
                w.OpenActions();
                await Task.Delay(700);
                Shot($"{theme}-empty-actions");
                w.CloseActionsForQa();
            }
            foreach (var (theme, worst) in new[] { ("light", Brushes.Black), ("dark", Brushes.White) })
            {
                Theme.Apply(theme);
                backdrop.Background = worst;
                w.Go(Mode.Root, "메모");
                await Task.Delay(700);
                Shot($"{theme}-worst");
            }
        }
        finally
        {
            w.Hide();
            host.Chats.Threads.Remove(talk);
            foreach (var t in past) host.Chats.Threads.Remove(t);
        }
    }
}
