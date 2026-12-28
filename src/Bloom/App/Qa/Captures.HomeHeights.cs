using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Music;
using Bloom.Native;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    /// Two columns of these widths, which the pictures below have.
    private const double NarrowColumn = 360, WiderColumn = 480;

    /// The launcher's height that holds all of them at their highest.
    private const double TallHome = 1240;

    /// `--qa-set homeheights`: the home's cards whose height can be set (token numbers and graph, week, player, system),
    /// as low as they go, as high as they are by themselves and at 180, in a column of 360 and of 480 and over both, and
    /// the token blocks drawn as one with a height set for the graph; in every style, and 글래스 in light too.
    /// homeheights.txt: whether the low volume and switches do with the keys what the usual ones do.
    private static async Task HomeHeightScreens(Host host, Launcher w, string dir)
    {
        var log = new StringBuilder();
        var real = PcSwitches.Now;
        string was = Settings.Current.UiStyle;
        var pc = HomePc();
        string[] first = [TokenViews.Summary, Home.SystemKey, "player"], second = [TokenViews.Chart, "week", "timers"];
        async Task Take(string name)
        {
            w.Go(Mode.Root, "");
            await Task.Delay(250);
            await Snap(w, dir, name);
        }
        void Lay(IEnumerable<string> left, IEnumerable<string> right, double? height, int span = 1)
        {
            SetHome(left.Select(key => (key, 0, 3)).Concat(right.Select(key => (key, 1, 3))));
            foreach (string key in left.Concat(right))
            {
                Home.SetSpan(key, span);
                Home.SetHeight(key, height);
            }
        }
        try
        {
            PcSwitches.Now = pc;
            Engine.ForgetPcForQa();
            for (int i = 0; i < 60 && !host.Apps.Ready; i++) await Task.Delay(100);
            TokenStats.SetForQa(TokenDemo.View);
            OtherApps.SetForQa(new MediaNow("Spotify.exe", Tr("새벽 산책", "Morning Walk"), Tr("데모 테이프", "Demo Tape"), MediaStatus.Playing,
                TimeSpan.FromSeconds(74), TimeSpan.FromSeconds(212), true, true, true, false));
            Timers.Add("timer", Tr("집중", "Focus"), DateTime.Now.AddMinutes(25));
            foreach (var (day, words) in new[] { (0, Tr("견적서 보내기", "Send the quote")), (2, Tr("디자인 리뷰", "Design review")), (2, Tr("치과", "Dentist")), (2, Tr("장보기", "Groceries")), (2, Tr("전화하기", "Call back")), (5, Tr("원고 넘기기", "Hand in the draft")) })
                Timers.Add("reminder", words, DateTime.Today.AddDays(day).AddHours(23));
            (w.Width, w.Height) = ((NarrowColumn + WiderColumn) * Theme.Scale, TallHome * Theme.Scale);
            Settings.Current.HomeColumnCount = 2;
            Settings.Current.HomeSplit = NarrowColumn / (NarrowColumn + WiderColumn);
            foreach (var (style, theme) in DrawnStyles.Select(s => (s, "dark")).Append((UiStyle.GlassKey, "light")))
            {
                Settings.Current.UiStyle = style;
                UiStyle.RaiseChanged();
                Theme.Apply(theme);
                string p = $"{style}-{theme}";
                foreach (var (name, height) in new (string, double?)[] { ("least", 1), ("own", null), ("high", 180) })
                {
                    Lay(first, second, height);
                    await Take($"{p}-{name}-a");
                    Lay(second, first, height);
                    await Take($"{p}-{name}-b");
                    // over both columns the token blocks are drawn as one too
                    Lay(first.Concat(second), [], height, span: 2);
                    await Take($"{p}-{name}-both");
                }
                // the numbers alone, and higher than their one line takes by itself
                Lay([TokenViews.Summary], [], HomeCard.Least, span: 2);
                await Take($"{p}-alone");
                string[] tokens = [TokenViews.Summary, TokenViews.Chart, TokenViews.Models];
                foreach (var (name, chart, span) in new (string, double?, int)[] { ("low", 1, 1), ("own", null, 1), ("graph", 180, 1), ("low-wide", 1, 2), ("own-wide", null, 2), ("graph-wide", 220, 2) })
                {
                    Lay(tokens, [], null, span);
                    Home.SetHeight(TokenViews.Chart, chart);
                    await Take($"{p}-joined-{name}");
                }
                // over the whole of a launcher of the usual width
                double narrow = w.Width;
                w.Width = 1240 * Theme.Scale;
                await Take($"{p}-joined-full");
                w.Width = narrow;
            }
            Settings.Current.UiStyle = UiStyle.DefaultKey;
            UiStyle.RaiseChanged();
            Theme.Apply("dark");
            Lay(first, second, 1);
            w.Go(Mode.Root, "");
            await Task.Delay(300);
            await HomeSystemKeys(w, pc, (what, ok) => log.AppendLine($"{(ok ? "ok    " : "FAILED")} {what}"));
            foreach (string style in DrawnStyles)
            {
                Settings.Current.UiStyle = style;
                UiStyle.RaiseChanged();
                Theme.Apply("dark");
                foreach (string row in new[] { "sys:mute", "sys:mic", "sys:dark" })
                {
                    w.Go(Mode.Root, "");
                    await Task.Delay(200);
                    w.SelectRow(row);
                    await Snap(w, dir, $"{style}-chosen-{row[4..]}");
                }
            }
        }
        finally
        {
            PcSwitches.Now = real;
            Engine.ForgetPcForQa();
            Settings.Current.UiStyle = was;
            TokenStats.Attach(null);
            File.WriteAllText(Path.Combine(dir, "homeheights.txt"), log.ToString());
        }
    }
}
