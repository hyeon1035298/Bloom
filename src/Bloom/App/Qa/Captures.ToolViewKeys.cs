using System;
using System.Linq;
using System.Text;
using System.Windows.Input;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    /// The keys of the timer, calendar and system views, pressed on the search line one after another, and whether each
    /// did what the footer says. `pc` is the made-up PC they act on; the timers are the capture's own.
    private static void ToolViewKeys(Launcher w, MadeUpPc pc, StringBuilder log)
    {
        void Check(string what, bool ok) => log.AppendLine($"{(ok ? "ok    " : "FAILED")} {what}");
        void Day(Key key, int days)
        {
            w.QaPress(key);
            Check($"calendar {key}: {days} days from today", w.QaCalendarDay == DateTime.Today.AddDays(days));
        }

        w.Go(Mode.Calendar, "");
        Day(Key.Right, 1);
        Day(Key.Down, 8);
        Day(Key.Left, 7);
        Day(Key.Up, 0);
        w.CalendarGoForQa(Timers.Waiting.First().DueAt.Date.AddDays(-1));
        long due = Timers.Waiting.First().Due;
        w.QaPress(Key.Enter);
        Check("calendar Enter on an empty day: nothing selected or postponed", w.Selected is null && Timers.Waiting.First().Due == due);
        w.QaPress(Key.Tab);
        Check("calendar Tab on an empty day: the next reminder", w.Selected?.Id == "timer:" + Timers.Waiting.First().Id);
        w.CalendarGoForQa(Timers.Waiting.First().DueAt.Date);
        string? first = w.Selected?.Id;
        w.QaPress(Key.Tab);
        Check("calendar Tab: the day's next row", w.Selected?.Id is { } next && next != first && w.QaCalendarDay == Timers.Waiting.First().DueAt.Date);

        (pc.Level, pc.SpeakersMuted, pc.MicMuted) = (50, false, false);
        Engine.ForgetPcForQa();
        w.Go(Mode.System, "");
        w.QaPress(Key.Left);
        Check("system Left: quieter", LevelIs(pc, 50 - VolumeLevel.Step));
        w.QaPress(Key.Right);
        w.QaPress(Key.Right);
        Check("system Right: louder", LevelIs(pc, 50 + VolumeLevel.Step));
        w.QaPress(Key.Enter);
        Check("system Enter on the volume: muted", pc.SpeakersMuted == true);
        w.QaPress(Key.Down);
        w.QaPress(Key.Enter);
        Check("system Enter on the first switch: the microphone is off", pc.MicMuted == true);
        w.SelectRow("sys:output:" + pc.Devices[^1].Id);
        w.QaPress(Key.Enter);
        Check("system Enter on an output device: it is the one in use", pc.Devices[^1].Default);
        w.Go(Mode.System, Tr("볼륨 30", "volume 30"));
        Check("system typed: mixer first, value second", w.ResultIdsForQa().Take(2).SequenceEqual(["sys:mute", "sys:setvolume"]));
        w.QaPress(Key.Enter);
        Check("system typed Enter: mute toggled, no increase", pc.SpeakersMuted == false && LevelIs(pc, 50 + VolumeLevel.Step));
        w.SelectRow("sys:setvolume");
        w.Selected?.Run?.Invoke();
        Check("system typed value: only the chosen step sets it", LevelIs(pc, 30));

        Timers.Clear();
        w.Go(Mode.Timers, "");
        w.QaPress(Key.Enter);
        Check("timer Enter with none running: 5 minutes start", Timers.Waiting.Count() == 1 && w.Selected?.Id == "timer:" + Timers.Waiting.First().Id);
        w.QaPress(Key.Enter);
        Check("timer Enter on the stage: 5 minutes more", Timers.Waiting.First().Left > TimeSpan.FromMinutes(9));
        bool Sample(string id) => id.StartsWith("timer:sample:", StringComparison.Ordinal);
        Check("timer examples hidden while a timer waits", !w.ResultIdsForQa().Any(Sample));
        w.Selected!.MoreActions!()[0].Run();
        w.Refresh(true);
        Check("timer pause: no deadline", !Timers.Waiting.Any() && Timers.WithPaused.Single().PausedLeft > 0);
        w.Selected!.MoreActions!()[0].Run();
        Check("timer resume: scheduled again", Timers.Waiting.Single().Left > TimeSpan.FromMinutes(9));
        w.RunSelected("Ctrl+Delete");
        w.Refresh(false);
        Check("timer cancel: examples back", !Timers.WithPaused.Any() && w.ResultIdsForQa().Any(Sample));
        string example = w.ResultIdsForQa().FirstOrDefault(Sample)
            ?? throw new InvalidOperationException($"Missing timer samples. Timers: {Timers.WithPaused.Count()}, results: {string.Join(' ', w.ResultIdsForQa())}.");
        w.SelectRow(example);
        w.QaPress(Key.Enter);
        Check("timer Enter on an example: it is in the search line", w.QaQueryText.Length > 0 && w.Selected?.Id == "timer:start");
        w.QaPress(Key.Enter);
        Check("timer Enter on the typed line: it is added", Timers.Waiting.Count() == 1 && w.QaQueryText.Length == 0);
        Timers.Clear();
    }
}
