using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set settings-own` (with `--demo`): the two pages of the settings that hold what is the user's, on made-up accounts
/// and data, in each 스타일 and theme: 설정 › AI 계정 with an account in every state, the menus its lines open and the line
/// its name is typed on, and 설정 › 데이터 empty, with its empty lines opened, and with something in every line.
internal static partial class Captures
{
    private static async Task SettingsOwnScreens(Host host, Launcher w, string dir)
    {
        if (!Paths.IsDev) return;
        var s = Settings.Current;
        string was = s.UiStyle, wasTheme = s.Theme;
        AiUsage.SetForQa();
        host.SetupForQa = SetupSamples.Make(SetupState.Ready, SetupState.NeedsSignIn, SetupState.Missing);
        var sw = new SettingsWindow(host) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false, Height = 1500 };
        var view = sw.ViewForQa;
        view.DataRunsForQa = new();
        sw.Show();
        try
        {
            await Looks(async at =>
            {
                sw.Page("data");
                await Until(() => view.DataSettledForQa);
                await Save(at + "data-1-empty");
                view.UnfoldForQa(Tr("대화와 기록", "Chats & History"), true);
                await Save(at + "data-2-opened");
                view.UnfoldForQa(Tr("대화와 기록", "Chats & History"), false);
            });

            foreach (var (id, kind, mail, alias) in new[] { ("claude-qa1", "claude", "studio@example.com", Tr("작업용", "Work")), ("claude-qa2", "claude", "second@example.com", null), ("chatgpt-qa1", "chatgpt", "team@example.com", null) })
            {
                string home = Path.Combine(Paths.Local, "accounts", id);
                s.AiAccounts.Add(new AiAccount { Id = id, Kind = kind, Home = home, Email = mail, Alias = alias });
                if (id != "claude-qa2") Zeros(AiAccounts.SignInFile(AiAccounts.Find(id)!)!, 2); // this one is signed out
                Zeros(Path.Combine(home, kind == "claude" ? "projects" : "sessions", "qa.jsonl"), 420_000);
            }
            AiAccounts.UseForChat("claude", "claude-qa1");
            AiAccounts.Find(AiAccounts.DefaultClaude)!.Hidden = true;
            AiUsage.FailForQa(AiAccounts.DefaultChatGpt);
            ApiKeys.Set("openai", "qa");
            SeedData(host);
            await Task.Delay(1500); // the stores' savers write
            AutoBackup.Make();
            // Keep both of yesterday's examples on that day even when the pictures are taken before 03:00.
            var yesterday = DateTime.Today.AddDays(-1);
            foreach (var (day, before) in new[] { (yesterday.AddHours(9), false), (yesterday.AddHours(12), true), (yesterday.AddDays(-1), false), (yesterday.AddDays(-4), false) })
            {
                string copy = Path.Combine(AutoBackup.Folder, BackupCopy.NameOf(day, before));
                File.Copy(AutoBackup.Copies()[0].File, copy);
                File.SetLastWriteTime(copy, day);
            }
            await Looks(async at =>
            {
                sw.Page("accounts");
                sw.Page("data"); // come to anew, it measures
                await Until(() => view.DataSettledForQa);
                await Save(at + "data-3-full");
                view.GroupForQa(Tr("백업과 옮기기", "Backup and Transfer"));
                await Save(at + "data-4-settings");
                await Menu(at + "menu-backup", view.BackupChoices(AutoBackup.Copies()), Tr("되돌릴 백업", "Backup to restore"));
                Demo.On = false; // the names of the accounts, which are made up here
                sw.Page("accounts");
                await Save(at + "accounts");
                view.GroupForQa(Tr("사용량", "Usage"));
                await Save(at + "accounts-usage");
                sw.Height = 760;
                sw.Width = sw.MinWidth;
                await Save(at + "accounts-narrow");
                (sw.Width, sw.Height) = (1240, 1500);
                view.AccountChoices(AiAccounts.Find("claude-qa1")!).First(i => i.Title == Tr("표시 이름 바꾸기", "Change display name")).Run();
                await Save(at + "accounts-name");
                Demo.On = true;
                await Menu(at + "menu-default", view.AccountChoices(AiAccounts.Find(AiAccounts.DefaultChatGpt)!));
                await Menu(at + "menu-added", view.AccountChoices(AiAccounts.Find("claude-qa2")!));
                await Menu(at + "menu-key", view.ApiKeyChoices(ApiProviders.All.First(p => p.Id == "openai")));
            });
        }
        finally
        {
            Demo.On = true;
            host.SetupForQa = null;
            ApiKeys.Remove("openai");
            s.Theme = wasTheme;
            SettingEffects.UiStyle(was);
            sw.Close();
        }

        async Task Looks(Func<string, Task> take)
        {
            foreach (string style in DrawnStyles)
                foreach (string theme in new[] { "dark", "light" })
                {
                    s.Theme = theme;
                    SettingEffects.UiStyle(style);
                    await take($"{style}-{theme}-");
                }
        }

        async Task Save(string name)
        {
            await Task.Delay(300);
            await SaveSettings(sw, Path.Combine(dir, $"{Lang.Code}-{name}.png"));
        }

        // the menu's own card, without the popup it opens in
        async Task Menu(string name, System.Collections.Generic.List<ActionItem> items, string? title = null)
        {
            var card = new Border { Child = new PopupMenu().Sample(items, 0, title), Background = Theme.P.Solid };
            card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            card.Arrange(new Rect(card.DesiredSize));
            await Task.Delay(50);
            Shots.Save(card, Path.Combine(dir, $"{Lang.Code}-{name}.png"));
        }
    }
}
