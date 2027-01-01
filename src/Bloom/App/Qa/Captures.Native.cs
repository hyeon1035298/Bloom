using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    // Exercise the same controls and the same draft as real navigation, without sending a prompt.
    private static async Task NativeScreens(Host host, Launcher w, string dir)
    {
        if (!host.Opt.Demo) throw new InvalidOperationException("Use --demo for the workspace scenes.");
        var s = Settings.Current;
        var keep = (w.Width, w.Height, s.UiStyle, s.HomeSidebarHidden, s.QuickAiComposer, s.Animation);
        var talk = QuickTalk();
        TokenStats.SetForQa(TokenDemo.View);
        Segmented Tab(string id) => Seen<Segmented>(w.FrameForQa).Single(x => x.IsVisible && x.Value == id);
        const string draft = "Bloom 48%";
        TextBox Editor() => Seen<TextBox>(w.FrameForQa).Single(x => x.IsVisible && x.Text == draft);
        var timers = new[]
        {
            Timers.Add("timer", Tr("집중", "Focus"), DateTime.Now.AddSeconds(15 * 60 + 41)),
            Timers.Add("reminder", Tr("빨래 확인", "Check the laundry"), DateTime.Now.AddMinutes(39)),
            Timers.Add("reminder", Tr("영상 업로드", "Upload the video"), DateTime.Today.AddDays(1).AddHours(9)),
            Timers.Add("reminder", Tr("디자인 리뷰", "Design review"), DateTime.Today.AddDays(2).AddHours(15)),
        };
        timers[0].Started = timers[0].Due - (long)TimeSpan.FromMinutes(25).TotalMilliseconds;
        try
        {
            foreach (string style in DrawnStyles)
                foreach (string theme in new[] { "dark", "light" })
                {
                    s.UiStyle = style;
                    s.HomeSidebarHidden = false;
                    s.Animation = (style, theme) switch { ("dew", "light") => "off", ("dew", "dark") => "reduced", _ => "on" };
                    UiStyle.RaiseChanged();
                    Theme.Apply(theme);
                    string tag = $"{Lang.Code}-{style}-{theme}";
                    Task Take(string scene) => Snap(w, dir, $"{tag}-{scene}");
                    (w.Width, w.Height) = (1184, 700);
                    await Shot(w, dir, tag + "-home", Mode.Root, "");
                    Tab("home").PickBeside(1);
                    if (UiStyle.Liquid)
                    {
                        await Task.Delay(260);
                        Segmented Accounts() => Seen<Segmented>(w.FrameForQa).Single(x => x.IsVisible &&
                            (x.Value == "overview" || x.Value.StartsWith("account:", StringComparison.Ordinal)));
                        if (Accounts().Value == "overview") Accounts().PickBeside(1);
                        await Take("account");
                        var days = Tab(nameof(ActivityPeriod.Daily));
                        if (Seen<TokenActivity>(w.FrameForQa).Count(x => x.IsVisible) != 2)
                            throw new InvalidOperationException("Account has no chart.");
                        days.PickBeside(1);
                        await Take("weekly");
                        Tab(nameof(ActivityPeriod.Weekly)).PickBeside(1);
                        await Take("cumulative");
                        Tab(nameof(ActivityPeriod.Cumulative)).PickBeside(-2);
                        Accounts().PickBeside(1);
                        s.HomeSidebarHidden = true;
                        w.RefreshHomeSidebar();
                        await Take("other");
                        s.HomeSidebarHidden = false;
                        w.RefreshHomeSidebar();
                        (w.Width, w.Height) = (900, 560);
                        await Take("narrow");
                        w.QaCheckCorner();
                        (w.Width, w.Height) = (1184, 700);
                        Accounts().PickBeside(-4);
                    }
                    await Take("month");
                    var period = Tab(nameof(TokenPeriod.Month));
                    var details = Seen<ScrollViewer>(w.FrameForQa).Single(v => v.IsVisible && v.IsAncestorOf(period));
                    if (details.ScrollableHeight >= 1)
                        throw new InvalidOperationException($"The usage page needs {details.ScrollableHeight} extra pixels at 1184 × 700.");
                    Timers.SetPaused(timers[0].Id, true);
                    await Take("paused");
                    Timers.SetPaused(timers[0].Id, false);
                    Tab(nameof(TokenPeriod.Month)).PickBeside(1);
                    await Take("week");
                    Tab(nameof(TokenPeriod.Week)).PickBeside(1);
                    await Take("day");
                    (w.Width, w.Height) = (900, 560);
                    await Take("short");
                    Tab(nameof(TokenPeriod.Day)).PickBeside(-2);
                    Tab("usage").PickBeside(-1);
                    (w.Width, w.Height) = (1184, 700);
                    s.HomeSidebarHidden = true;
                    w.RefreshHomeSidebar();
                    await Take("folded");
                    s.HomeSidebarHidden = false;
                    w.RefreshHomeSidebar();
                    w.ToggleHomeEdit();
                    await Task.Delay(320);
                    w.ChooseForQa("usage");
                    await Take("edit");
                    Tab(nameof(HomeHead.Small)).PickBeside(1);
                    await Take("large");
                    if (Home.Of("usage")?.Head != HomeHead.Large) throw new InvalidOperationException("The title size was not applied to the selected block.");
                    w.UndoForQa();
                    await Task.Delay(160);
                    if (Home.Of("usage")?.Head == HomeHead.Large) throw new InvalidOperationException("Undo did not restore the block heading.");
                    w.PullEdgeForQa(1, 1, new Vector(-56, 36), drop: false);
                    await Take("resize");
                    w.PullEdgeForQa(1, 1, new Vector(-56, 36));
                    await Take("drop");
                    w.UndoForQa();
                    w.ToggleHomeEdit();
                    (w.Width, w.Height) = (640, 520);
                    await Take("single");
                    (w.Width, w.Height) = (960, 600);
                    s.QuickAiComposer = false;
                    w.ShowChat(talk, draft);
                    await Take("quick");
                    Editor().Select(6, 3);
                    foreach (bool large in new[] { true, false })
                    {
                        s.QuickAiComposer = large;
                        w.RefreshQuickAiComposer();
                        await Take(large ? "composer" : "return");
                        if (Editor().SelectedText != "48%" || Editor().AcceptsReturn != large)
                            throw new InvalidOperationException("A Quick AI presentation change lost the selection or the input mode.");
                    }
                }
        }
        finally
        {
            foreach (var timer in timers) Timers.Remove(timer.Id);
            (w.Width, w.Height, s.UiStyle, s.HomeSidebarHidden, s.QuickAiComposer, s.Animation) = keep;
            UiStyle.RaiseChanged();
        }
    }
}
