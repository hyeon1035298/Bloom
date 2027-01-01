using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set setup` (with `--demo --lang <code>`): where Bloom meets an AI tool that is not ready, on made-up rows
/// (SetupSamples), in the style of the data folder, light and dark: the lines of 설정 › AI 계정 and the one in 설정 › AI 채팅,
/// a chat nothing was asked in, one whose answer failed, the model menu, quick AI's error and the home's empty AI blocks.
/// Nothing is looked for, downloaded or signed in to.
internal static partial class Captures
{
    private static async Task SetupScreens(Host host, Launcher w, string dir)
    {
        var s = Settings.Current;
        AiUsage.SetForQa();
        s.AiProvider = "claude";
        var t3 = T3Agent.Installed;
        T3Agent.Installed = () => false;
        try
        {
            foreach (string theme in new[] { "light", "dark" })
            {
                s.Theme = theme;
                Theme.Apply(theme);
                string at = $"{Code}-{theme}-setup-";
                foreach (var (name, claude, chatgpt, omp) in new[]
                         {
                             ("1-missing", SetupState.Missing, SetupState.Missing, SetupState.Missing),
                             ("2-installing", SetupState.Installing, SetupState.NeedsSignIn, SetupState.SigningIn),
                             ("3-ended", SetupState.Ready, SetupState.Failed, SetupState.Cancelled),
                             ("4-found", SetupState.Installed, SetupState.Ready, SetupState.Looking),
                         })
                {
                    host.SetupForQa = SetupSamples.Make(claude, chatgpt, omp);
                    await Page("accounts", at + name);
                }
                host.SetupForQa = SetupSamples.Make(SetupState.Missing);
                await Page("ai", at + "5-aichat");

                var cw = new ChatWindow(host, host.Chats.New()) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false, Width = 1060, Height = 760 };
                cw.Show();
                await Take(cw, () => cw.Capture(Path.Combine(dir, at + "6-newchat.png")));
                cw.Close();
                var fresh = host.Chats.New();
                w.ShowChat(fresh);
                await Snap(w, dir, at + "7-launcher-chat");
                // the menu's own card, without the popup it opens in
                var card = new T3ModelMenu(host.Chats.T3, fresh, quick: true, () => true, _ => { }, () => { }, () => { }) { ApplyLocal = (_, _, _) => { }, AddTools = host.InstallTools }.Build();
                MenuCard.Open(card);
                card.Margin = default;
                card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                card.Arrange(new Rect(card.DesiredSize));
                Shots.Save(card, Path.Combine(dir, at + "8-models.png"));
                w.ShowChat(new ChatThread
                {
                    Id = "setup-qa",
                    Model = AiModels.ClaudeDefault(),
                    Messages =
                    {
                        new ChatMessage { Role = "user", Text = Tr("이 문장을 다듬어 주세요", "Polish this sentence") },
                        new ChatMessage { Role = "assistant", Error = true, Text = AiErrors.ClaudeMissing },
                    },
                });
                await Snap(w, dir, at + "9-error");

                host.Quick.Source = Tr("내일 회의는 3시입니다.", "The meeting is at three tomorrow.");
                (host.Quick.Action, host.Quick.Error) = ("summarize", AiErrors.ClaudeMissing);
                await Shot(w, dir, at + "10-quick", Mode.Quick, "");
                s.Notices = true;
                SetHome([("usage", 0, 0), ("aiwork", 0, 0), ("timers", 1, 3), ("favorites", 1, 0)]);
                if (!Favorites.Has("cmd:ai") && Search.SystemItems.Find("cmd:ai") is { } chat) Favorites.Add(new Favorites.Entry { Id = chat.Id, Kind = chat.Kind, Title = chat.Title, Target = chat.Target });
                w.Refresh(true);
                await Shot(w, dir, at + "11-home", Mode.Root, "");
            }
        }
        finally
        {
            host.SetupForQa = null;
            T3Agent.Installed = t3;
        }

        async Task Page(string key, string name)
        {
            var sw = new SettingsWindow(host) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false, Height = 760 };
            sw.Show();
            sw.Page(key);
            await Take(sw, () => sw.Capture(Path.Combine(dir, name + ".png")));
            sw.Close();
        }

        static async Task Take(Window of, Action take)
        {
            await Task.Delay(500);
            await of.Dispatcher.InvokeAsync(take, DispatcherPriority.ApplicationIdle);
        }
    }
}
