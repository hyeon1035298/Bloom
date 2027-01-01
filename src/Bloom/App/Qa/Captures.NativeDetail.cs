using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Threading;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    /// A saved five-block page, and a conversation with an attachment. No provider, player or shell is contacted.
    private static async Task NativeDetailScreens(Host host, Launcher w, string dir)
    {
        if (!host.Opt.Demo) throw new InvalidOperationException("Use --demo for the detail scenes.");
        var home = HomeState.Now();
        var s = Settings.Current;
        var saved = (w.Width, w.Height, s.UiStyle, s.HomeSidebarHidden);
        var timer = Timers.Add("timer", Tr("집중", "Focus"), DateTime.Now.AddMinutes(16));
        timer.Started = timer.Due - (long)TimeSpan.FromMinutes(25).TotalMilliseconds;
        var talk = LogThread("qa-detail");
        talk.Created = talk.Updated = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        talk.Messages[0].Files = ["server.log"];
        var reply = talk.Messages[^1];
        reply.Work = new AnswerWork { Read = 1 };
        reply.Tools = ["server.log"];
        reply.Text += "\n\n|UTC+9|%|\n|---|---:|\n|03:00 – 04:00|62%|\n|04:00 – 05:00|23%|\n|05:00 – 06:00|15%|";
        host.Chats.Threads.Insert(0, talk);
        try
        {
            s.HomeSidebarHidden = false;
            HomePlayer.SetForQa(HomeSamples.Song with { Cover = MadeUpCover() });
            HomeWidget[] cards =
            [
                new() { Key = "usage", W = 12, H = 4 },
                new() { Key = Home.CommandsKey, W = 12, H = 4 },
                new() { Key = Home.FavoritesKey, W = 12, H = 3, Head = HomeHead.None },
                new() { Key = "timers", W = 7, H = 3 },
                new() { Key = "player", X = 7, W = 5, H = 3 },
            ];
            var off = Home.Kinds.Where(k => cards.All(c => c.Key != k.key)).Select(k => new HomeWidget { Key = k.key, On = false });
            var page = new HomeState(Home.Ordered([.. cards, .. off]), 2, 0.5, null, 14);
            foreach (string style in DrawnStyles)
            {
                s.UiStyle = style;
                UiStyle.RaiseChanged();
                var chat = new ChatWindow(host, talk)
                {
                    WindowStartupLocation = WindowStartupLocation.Manual,
                    Left = -32000,
                    Top = -32000,
                    ShowActivated = false,
                    Width = 1184,
                    Height = 700,
                };
                chat.Show();
                try
                {
                    foreach (string theme in new[] { "dark", "light" })
                    {
                        Theme.Apply(theme);
                        string tag = $"{Lang.Code}-{style}-{theme}";
                        page.PutBack();
                        (w.Width, w.Height) = (1184, 700);
                        await Shot(w, dir, tag + "-arranged", Mode.Root, "");
                        if (w.HomeForQa.Sheet is not { } sheet || sheet.Shown.Places.Count != cards.Length)
                            throw new InvalidOperationException("The five-block home is incomplete.");
                        if (sheet.Height > sheet.Window.Height + 0.5)
                            throw new InvalidOperationException($"The last two blocks overflow by {sheet.Height - sheet.Window.Height} pixels.");
                        foreach (bool stop in new[] { true, false })
                        {
                            var row = Seen<Row>(w.HomeForQa).Single(r => r.Item?.Id == "timer:" + timer.Id && r.IsVisible);
                            var name = stop ? Tr("일시 정지", "Pause") : Tr("계속", "Resume");
                            var key = Seen<InvokeBorder>(row).Single(b => b.ToolTip as string == name);
                            ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(key).GetPattern(PatternInterface.Invoke)!).Invoke();
                            await Task.Delay(300);
                            if ((timer.PausedLeft is not null) != stop) throw new InvalidOperationException("The compact timer did not change state.");
                            if (stop) await Snap(w, dir, tag + "-paused");
                        }
                        w.ToggleHomeEdit();
                        await Task.Delay(300);
                        await Snap(w, dir, tag + "-editing");
                        w.ToggleHomeEdit();
                        if (!page.Same(HomeState.Now())) throw new InvalidOperationException("Opening the editor changed a saved page.");

                        async Task Show(string scene, bool open)
                        {
                            await Task.Delay(250);
                            await chat.Dispatcher.InvokeAsync(() => chat.Capture(Path.Combine(dir, $"{tag}-{scene}.png")), DispatcherPriority.ApplicationIdle);
                            var panel = Seen<ChatDetailPanel>(chat).Single();
                            if (panel.IsVisible != open)
                                throw new InvalidOperationException("Unexpected chat detail visibility in " + scene);
                            if (open && Seen<GaugeBar>(panel).Count(b => b.IsVisible) != UsageParts.Readings().Length)
                                throw new InvalidOperationException("The account bars do not match the visible accounts.");
                        }
                        void Toggle()
                        {
                            var key = Seen<InvokeBorder>(chat).Single(b => b.IsVisible && b.IsOn is not null && b.ToolTip as string == Tr("자세히", "Details"));
                            ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(key).GetPattern(PatternInterface.Invoke)!).Invoke();
                        }
                        await Show("details", true);
                        Toggle();
                        await Show("closed", false);
                        Toggle();
                        await Show("reopened", true);
                        chat.Width = 944;
                        await Show("narrow", false);
                        chat.Width = 1184;
                    }
                }
                finally { chat.Close(); }
            }
        }
        finally
        {
            if (w.HomeEditing) w.ToggleHomeEdit();
            HomePlayer.SetForQa(null);
            host.Chats.Threads.Remove(talk);
            Timers.Remove(timer.Id);
            home.PutBack();
            (w.Width, w.Height, s.UiStyle, s.HomeSidebarHidden) = saved;
            UiStyle.RaiseChanged();
        }
    }
}
