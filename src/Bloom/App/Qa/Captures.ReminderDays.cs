using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    /// A single reminder and a series side by side in the same views, including the tool before Enter.
    private static async Task RepeatScreens(Host host, Launcher w, string dir)
    {
        Settings.Current.HomeColumnCount = 2;
        SetHome([("timers", 0, 4), ("week", 1, 5)]);
        string weekly = Lang.En ? "every Monday at 9am meeting" : "매주 월요일 9시 회의";
        string friday = Lang.En ? "Friday 3pm call" : "금요일 3시 전화";
        foreach (var (style, theme) in DrawnLooks)
        {
            Settings.Current.UiStyle = style;
            UiStyle.RaiseChanged();
            Theme.Apply(theme);
            Timers.Clear();
            var single = Add(friday);
            var series = Add(weekly);
            Add(Lang.En ? "every weekday 8am walk" : "평일 8시 산책");
            Add(Lang.En ? "every month on the 1st rent" : "매월 1일 월세");
            string p = $"{style}-{theme}";
            await Shot(w, dir, p + "-home", Mode.Root, "");
            await Shot(w, dir, p + "-answer", Mode.Root, weekly);
            await Shot(w, dir, p + "-timers", Mode.Timers, "");
            w.Go(Mode.Calendar, "");
            w.CalendarGoForQa(series.DueAt.Date.AddDays(7));
            await Snap(w, dir, p + "-calendar");
            w.Go(Mode.Root, "");
            host.Tools.Open("timers");
            var tool = host.Tools.Find("timers")!;
            var field = Descendants(tool.FrameForQa).OfType<TextBox>().Last();
            foreach (var (name, line) in new[] { ("day", friday), ("repeat", weekly) })
            {
                field.Text = line;
                await Task.Delay(450);
                var frame = tool.FrameForQa;
                SaveFloatSheet(Path.Combine(dir, $"{p}-tool-{name}.png"), new Border
                {
                    Width = frame.ActualWidth,
                    Height = frame.ActualHeight,
                    Background = new System.Windows.Media.VisualBrush(frame),
                });
            }
            host.Tools.Close(tool);
            SaveFloatSheet(Path.Combine(dir, p + "-alarm.png"), Bell(single), Bell(series));
        }

        static TimerEntry Add(string line)
        {
            var ask = TimeParse.Read(line, timerField: true)!;
            return Timers.Add(ask.Kind, ask.Label, ask.Due, ask.Repeat);
        }

        static FrameworkElement Bell(TimerEntry entry)
        {
            var alarm = new AlarmWindow(entry, _ => { }, false);
            var card = (FrameworkElement)alarm.Content;
            alarm.Content = null;
            alarm.Close();
            return card;
        }
    }

    /// `--qa-set reminderdays`: reminders on a day that the line names or the calendar has chosen, in both styles and
    /// themes: typed on the home line, in the timer view, in the calendar and in the timer tool, a time that has passed,
    /// and how the days read in the lists. reminderdays.txt: the first row of each and what the timer tool added.
    private static async Task ReminderDayScreens(Host host, Launcher w, string dir)
    {
        var log = new StringBuilder();
        string was = Settings.Current.UiStyle;
        var picked = DateTime.Today.AddDays(9);
        async Task Take(string name, Mode mode, string text, DateTime? day = null)
        {
            w.Go(mode, "");
            if (day is { } d) w.CalendarGoForQa(d);
            if (text.Length > 0) w.SetTextForQa(text);
            await Task.Delay(350);
            await Snap(w, dir, name);
            log.AppendLine($"{name}: «{text}» → {w.Selected?.Title} | {w.Selected?.Subtitle}");
        }
        try
        {
            foreach (string style in DrawnStyles)
            {
                Settings.Current.UiStyle = style;
                UiStyle.RaiseChanged();
                foreach (string theme in new[] { "dark", "light" })
                {
                    Theme.Apply(theme);
                    Timers.Clear();
                    Timers.Add("reminder", Tr("빨래 확인", "Check the laundry"), DateTime.Now.AddMinutes(39));
                    Timers.Add("reminder", Tr("영상 업로드", "Upload the video"), DateTime.Today.AddDays(1).AddHours(9));
                    Timers.Add("reminder", Tr("디자인 리뷰", "Design review"), DateTime.Today.AddDays(5).AddHours(15));
                    Timers.Add("reminder", Tr("건강검진", "Checkup"), DateTime.Today.AddMonths(1).AddHours(10));
                    string p = $"{style}-{theme}";
                    await Take($"{p}-01-home", Mode.Root, "");
                    await Take($"{p}-02-typed-weekday", Mode.Root, Tr("금요일 3시 회의 알림", "friday 3pm meeting reminder"));
                    await Take($"{p}-03-typed-tomorrow", Mode.Root, Tr("내일 9시 업로드 알림", "tomorrow 9am upload reminder"));
                    await Take($"{p}-04-typed-passed", Mode.Root, Tr("오늘 0시 회의 알림", "today 0:00 meeting reminder"));
                    await Take($"{p}-04b-typed-far", Mode.Root, Tr("12월 25일 저녁 7시 가족 모임 장소 예약 확인 알림", "dec 25 7pm check the table for the family dinner reminder"));
                    await Take($"{p}-04c-typed-length", Mode.Root, Tr("30분 뒤 빨래 확인", "check the laundry in 30 min"));
                    await Take($"{p}-05-typed-search", Mode.Root, Tr("금요일 3시 회의", "friday 3pm meeting"));
                    await Take($"{p}-06-timers", Mode.Timers, "");
                    await Take($"{p}-07-timers-typed", Mode.Timers, Tr("다음 주 화요일 저녁 7시 회식", "tuesday next week 7pm dinner"));
                    await Take($"{p}-08-timers-unread", Mode.Timers, Tr("회의", "meeting"));
                    await Take($"{p}-09-calendar", Mode.Calendar, "", picked);
                    await Take($"{p}-10-calendar-typed", Mode.Calendar, Tr("3시 회의", "3pm meeting"), picked);
                    await Take($"{p}-11-calendar-other-day", Mode.Calendar, Tr("금요일 3시 회의", "friday 3pm meeting"), picked);
                    await Take($"{p}-12-calendar-passed", Mode.Calendar, Tr("3시 회의", "3pm meeting"), DateTime.Today.AddDays(-2));
                    w.Go(Mode.Root, "");
                    host.Tools.Open("timers");
                    await Group(host, w, dir, $"{p}-13-tool");
                    var tool = host.Tools.Find("timers")!;
                    var field = Descendants(tool.FrameForQa).OfType<TextBox>().Last();
                    foreach (var (name, line) in new[] { ("14-tool-started", Tr("금요일 3시 회의", "friday 3pm meeting")), ("15-tool-passed", Tr("2020년 5월 5일 3시 소풍", "2020-05-05 3pm picnic")) })
                    {
                        field.Text = line;
                        field.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(field)!, Environment.TickCount, Key.Enter) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                        await Group(host, w, dir, $"{p}-{name}");
                        log.AppendLine($"{p}-{name}: «{line}» → {string.Join(", ", Timers.Waiting.Select(e => $"{e.Label} {Timers.WhenText(e.DueAt)}"))}");
                    }
                    host.Tools.Close(tool);
                }
            }
        }
        finally
        {
            Settings.Current.UiStyle = was;
            File.WriteAllText(Path.Combine(dir, "reminderdays.txt"), log.ToString());
        }
    }
}
