using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Bloom.Core;
using Bloom.Native;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    /// `--qa-set toolviews`: the timer, calendar and system views in both styles and themes, then what else each can show
    /// (several timers, none, a typed line, another day, muted, no sound device) and all three in a low, narrow window.
    /// The system view shows a made-up PC (MadeUpPc). toolviews.txt: the rows of each in the keyboard's order, then what
    /// their keys do (ToolViewKeys).
    private static Task ToolViewScreens(Host host, Launcher w, string dir) => ToolViews(w, dir, UiStyle.DefaultKey);

    /// `--qa-set toolviews-glass` (`edges`: the style): what else each can show, the small windows and the keys once
    /// more, in 글래스; before them an accent, a long list of long names, and the views after a style switch with one of
    /// them open.
    private static async Task ToolViews(Launcher w, string dir, string edges)
    {
        var log = new StringBuilder();
        string l = Lang.Code, was = Settings.Current.UiStyle, accent = Settings.Current.Accent;
        var real = PcSwitches.Now;
        var pc = MadeUpPc.WithAll();
        pc.Level = 30;
        pc.Bluetooth = false;
        PcSwitches.Now = pc;
        void Forget() => Engine.ForgetPcForQa();
        async Task Take(string name, Mode mode, string text = "", Action? then = null)
        {
            w.Go(mode, text);
            then?.Invoke();
            await Task.Delay(350);
            await Snap(w, dir, $"{l}-{name}");
            log.AppendLine($"{name}: {string.Join(" ", w.ResultIdsForQa())}");
        }
        try
        {
            pc.Devices = [new("a", Tr("스피커", "Speakers"), true), new("b", Tr("헤드폰", "Headphones"), false), new("c", Tr("모니터", "Monitor"), false), new("d", Tr("USB 오디오", "USB Audio"), false)];
            Forget();
            var focus = Timers.Add("timer", Tr("집중", "Focus"), DateTime.Now.AddSeconds(15 * 60 + 41));
            focus.Started = focus.Due - (long)TimeSpan.FromMinutes(25).TotalMilliseconds;
            Timers.Add("reminder", Tr("빨래 확인", "Check the laundry"), DateTime.Now.AddMinutes(39));
            Timers.Add("reminder", Tr("영상 업로드", "Upload the video"), DateTime.Today.AddDays(1).AddHours(9));
            Timers.Add("reminder", Tr("디자인 리뷰", "Design review"), DateTime.Today.AddDays(2).AddHours(15));
            string longName = Tr("분기 보고서 최종본을 재무팀과 법무팀에 함께 보내고 회신 받기", "Send the final quarterly report to finance and legal and get both replies");
            foreach (string style in edges == UiStyle.DefaultKey ? DrawnStyles : [])
            {
                Settings.Current.UiStyle = style;
                UiStyle.RaiseChanged();
                foreach (string theme in new[] { "dark", "light" })
                {
                    Theme.Apply(theme);
                    string p = $"{style}-{theme}";
                    await Take($"{p}-timer", Mode.Timers);
                    Timers.SetPaused(focus.Id, true);
                    await Take($"{p}-timer-paused", Mode.Timers);
                    Timers.SetPaused(focus.Id, false);
                    await Take($"{p}-calendar", Mode.Calendar);
                    await Take($"{p}-system", Mode.System);
                }
                Theme.Apply("dark");
                await Take($"{style}-calendar-day", Mode.Calendar, then: () => w.CalendarGoForQa(DateTime.Today.AddDays(1)));
                await Take($"{style}-system-second", Mode.System, then: () => w.SelectRow("sys:dark"));
            }
            void Wear(string style)
            {
                Settings.Current.UiStyle = style;
                UiStyle.RaiseChanged();
                Theme.Apply("dark"); // lays the window out for the style again
            }
            Wear(edges);
            if (edges != UiStyle.DefaultKey)
            {
                Settings.Current.Accent = "sky";
                Theme.Apply("dark");
                await Take("accent-timer", Mode.Timers);
                await Take("accent-system", Mode.System);
                await Take("accent-calendar", Mode.Calendar);
                Settings.Current.Accent = accent;
                Theme.Apply("dark");
                var many = new List<string> { Timers.Add("timer", longName, DateTime.Now.AddMinutes(9)).Id };
                for (int i = 0; i < 60; i++) many.Add(Timers.Add("reminder", longName, DateTime.Now.AddMinutes(10 + i)).Id);
                await Take("many-timer", Mode.Timers);
                await Take("many-calendar", Mode.Calendar);
                foreach (string id in many) Timers.Remove(id);
                foreach (var mode in new[] { Mode.Timers, Mode.System, Mode.Calendar, Mode.Layout, Mode.Emoji })
                {
                    w.Go(mode, "");
                    Wear(UiStyle.DefaultKey);
                    await Task.Delay(500); // the emoji are drawn anew in the other size
                    await Snap(w, dir, $"{l}-switched-{mode}-default");
                    Wear(edges);
                    await Task.Delay(500);
                    await Snap(w, dir, $"{l}-switched-{mode}-{edges}");
                }
            }
            await Take("x-calendar-empty", Mode.Calendar, then: () => w.CalendarGoForQa(DateTime.Today.AddDays(-3)));
            await Take("x-calendar-typed", Mode.Calendar, Tr("업로드", "upload"));
            await Take("x-calendar-add", Mode.Calendar, Tr("내일 9시 업로드", "tomorrow 9am upload"));
            await Take("x-timer-typed", Mode.Timers, Tr("15:30 회의", "15:30 meeting"));
            await Take("x-timer-unread", Mode.Timers, Tr("회의", "meeting"));
            await Take("x-system-typed", Mode.System, Tr("볼륨", "volume"));
            await Take("x-system-value", Mode.System, Tr("볼륨 30", "volume 30"));
            await Take("x-system-steps", Mode.System, then: () => w.StepVolume(-3));
            pc.SpeakersMuted = true;
            pc.Wifi = true;
            Forget();
            await Take("x-system-muted", Mode.System);
            (pc.Level, pc.SpeakersMuted, pc.MicMuted, pc.Devices) = (null, null, null, []);
            var programs = pc.Programs;
            pc.Programs = [];
            Forget();
            await Take("x-system-none", Mode.System);
            (pc.Level, pc.SpeakersMuted, pc.MicMuted) = (40, false, true);
            pc.Programs = programs;
            pc.Devices = [new("a", "스피커(Realtek High Definition Audio)", true), .. Enumerable.Range(1, 6).Select(i => new SystemControl.AudioDevice($"n{i}", $"Digital Audio Interface {i}", false))];
            Forget();
            await Take("x-system-many", Mode.System);

            double width = w.Width, height = w.Height;
            foreach (var (wide, tall) in new[] { (760, 476), (600, 360) })
            {
                w.Width = wide;
                w.Height = tall;
                await Task.Delay(200);
                await Take($"s{wide}-timer", Mode.Timers);
                await Take($"s{wide}-calendar", Mode.Calendar);
                await Take($"s{wide}-system", Mode.System);
                if (wide == 600)
                {
                    Timers.Extend(focus.Id, TimeSpan.FromHours(1));
                    await Take("s600-timer-hour", Mode.Timers);
                    await Take("s600-calendar-hour", Mode.Calendar, then: () => w.CalendarGoForQa(focus.DueAt.Date));
                    string label = focus.Label;
                    focus.Label = longName;
                    await Take("s600-calendar-long", Mode.Calendar, then: () => w.CalendarGoForQa(focus.DueAt.Date));
                    focus.Label = label;
                    Timers.Extend(focus.Id, TimeSpan.FromHours(-1));
                }
            }
            w.Width = width;
            w.Height = height;
            Timers.Add("timer", Tr("오븐", "Oven"), DateTime.Now.AddHours(1).AddMinutes(5));
            Timers.Add("timer", Tr("5분 타이머", "5 min timer"), DateTime.Now.AddMinutes(5));
            await Take("x-timer-several", Mode.Timers);
            foreach (var e in Timers.Waiting.Where(e => e.Kind == "timer").ToList()) Timers.Remove(e.Id);
            await Take("x-timer-none", Mode.Timers);
            Timers.Clear();
            await Take("x-timer-nothing", Mode.Timers);
            await Take("x-calendar-nothing", Mode.Calendar);
            Timers.Add("reminder", Tr("빨래 확인", "Check the laundry"), DateTime.Now.AddMinutes(1));
            Timers.Add("reminder", Tr("영상 업로드", "Upload the video"), DateTime.Now.AddMinutes(2));
            ToolViewKeys(w, pc, log);
        }
        finally
        {
            Settings.Current.UiStyle = was;
            PcSwitches.Now = real;
            File.WriteAllText(Path.Combine(dir, "toolviews.txt"), log.ToString());
        }
    }
}
