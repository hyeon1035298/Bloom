using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using Bloom.Core;
using Bloom.Native;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-glass <png>` with BLOOM_QA_GLASS_WINDOWS=tools: the launcher's tools on their real glass in the style
/// BLOOM_QA_GLASS_STYLE names, never activated: each one dark and light over the picture. The files, the clips
/// and the PC they show are made up.
internal static partial class Captures
{
    private static async Task GlassTools(Host host, string file, int display, Window backdrop, Win32.RECT monitor)
    {
        var w = host.Window;
        w.ShowActivated = false;
        string folder = Path.GetDirectoryName(file)!;
        var files = SampleFiles(Path.Combine(folder, "files"));
        SampleClips(host);
        var real = PcSwitches.Now;
        PcSwitches.Now = new MadeUpPc();
        Engine.ForgetPcForQa();
        var focus = Timers.Add("timer", Tr("집중", "Focus"), DateTime.Now.AddMinutes(15));
        focus.Started = focus.Due - (long)TimeSpan.FromMinutes(25).TotalMilliseconds;
        Timers.Add("reminder", Tr("빨래 확인", "Check the laundry"), DateTime.Now.AddMinutes(39));
        Timers.Add("reminder", Tr("영상 업로드", "Upload the video"), DateTime.Today.AddDays(1).AddHours(9));

        string Out(string name) => file.Replace(".png", $"-{name}.png");
        void Take(string name)
        {
            if (Covers(backdrop, monitor)) Grab(w.Handle, Out(name), monitor);
        }
        async Task Found()
        {
            string typed = Tr("견적", "quote");
            w.Go(Mode.Files, typed);
            await Task.Delay(500); // its own search answers first: none runs in a demo
            var items = files.Select(f => host.Engine.FromFile(f, true, typed)).ToList();
            w.QaRender(host.Engine.FileSections(typed, items));
            await Task.Delay(700);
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
                await Found();
                Take($"{theme}-files");
                foreach (var (mode, text) in new[] { (Mode.Clipboard, ""), (Mode.Emoji, ""), (Mode.Layout, ""), (Mode.Calendar, ""), (Mode.Timers, ""), (Mode.System, ""), (Mode.Color, "#e05a8a"), (Mode.Quicklinks, "") })
                {
                    w.Go(mode, text);
                    await Task.Delay(700);
                    Take($"{theme}-{mode}".ToLowerInvariant());
                }
            }
        }
        finally
        {
            w.Hide();
            PcSwitches.Now = real;
            Timers.Clear();
        }
    }
}
