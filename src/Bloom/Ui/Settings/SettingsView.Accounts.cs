using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Bloom.Ai;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// 설정 > AI 계정: the account list and add rows, each account's menu (AI chat pick, hide/show, sign in again, sign out)
/// and an added one's X (sign out), the CLI sign-in, the API keys (SettingsView.ApiKeys), and the usage the home shows
/// (how often, which value, the icons; folded: the ChatGPT checks, the usage file, the prices).
internal sealed partial class SettingsView
{
    private void PageAccounts(Settings s, string filter)
    {
        if (!Page("accounts", Tr("AI 계정", "AI Accounts"), G.Account, Tr("Claude · ChatGPT · Gemini 계정과 API 키, 홈의 사용량", "Claude · ChatGPT · Gemini accounts, API keys, and Home usage"), filter)) return;
        foreach (var (kind, title) in new[] { ("claude", "Claude"), ("chatgpt", "ChatGPT") })
        {
            Header(title, kind == "claude" ? Tr("한도에 닿아도 계정은 자동으로 바뀌지 않습니다", "Accounts do not switch automatically when a limit is reached") : null);
            // the accounts are the user's data, not settings lines: collecting skips them (and leaves AiAccounts alone)
            string chatId = collected is null ? AiAccounts.Chat(kind).Id : "";
            foreach (var a in collected is null ? AiAccounts.All.Where(a => a.Kind == kind).ToList() : [])
            {
                string status = UsageLogin.Running == a.Id ? Tr("로그인 진행 중 · 열린 터미널에서 마치세요", "Sign-in in progress · Finish in the open terminal")
                    : UsageLogin.Open(a) ? Tr("로그인 터미널이 열려 있음 · 닫으면 계정을 바꿀 수 있습니다", "Sign-in terminal is open · Close it to switch accounts")
                    : !AiAccounts.SignedIn(a) || AiUsage.Failed(a.Id) ? AiAccounts.NeedsSignIn(a, true)
                    : a.IsDefault ? (kind == "chatgpt" ? Tr("기본 계정 · Codex의 로그인", "Default account · Codex sign-in") : Tr("기본 계정 · Claude Code의 로그인", "Default account · Claude Code sign-in"))
                    : Tr("Bloom에서 추가한 계정", "Account added in Bloom");
                if (a.Hidden) status += Tr(" · 홈에서 숨김", " · Hidden from Home");
                if (!Demo.On && a.Alias is { Length: > 0 } && a.Email is { Length: > 0 } mail) status = mail + " · " + status; // the title is the user's own words
                var chip = a.Id == chatId ? Theme.T(Tr("AI 채팅에 사용 중", "Used for AI Chat"), 12, Theme.P.TextDim, Theme.Medium, false) : null;
                var account = a;
                Add(Demo.On ? title : AiAccounts.Label(a), status, a.IsDefault ? chip : SignOutEnd(chip, account), () => AccountMenu(account), null, filter);
                UsageIconRow(account, filter);
            }
            Add(Tr($"{title} 계정 추가…", $"Add {title} Account…"), Tr("새 터미널에서 공식 로그인 실행 · 브라우저에서 로그인", "Runs official sign-in in a new terminal · Sign in with your browser"), null, () =>
            {
                if (UsageLogin.Blocked(kind) is { } why)
                {
                    ConfirmWindow.Tell(Window.GetWindow(this), Tr($"{title} 계정 추가", $"Add {title} Account"), why);
                    return;
                }
                var a = AiAccounts.Add(kind);
                Build(lastFilter);
                _ = SignIn(a);
            }, null, filter);
        }
        Header("Gemini");
        string? agy = collected is null ? Found("agy|" + s.AgyPath, () => AntigravityUsage.FindCli(s.AgyPath)) : null;
        if (collected is null && agy is not null && AiAccounts.Find(AiAccounts.DefaultGemini) is { } gemini)
        {
            string status = AiUsage.Failed(gemini.Id) ? AiAccounts.NeedsSignIn(gemini, true) : Tr("기본 계정 · Antigravity CLI의 로그인", "Default account · Antigravity CLI sign-in");
            if (gemini.Hidden) status += Tr(" · 홈에서 숨김", " · Hidden from Home");
            Add(Demo.On ? "Gemini" : AiAccounts.Label(gemini), status, null, () => AccountMenu(gemini), null, filter);
            UsageIconRow(gemini, filter);
        }
        else
        {
            Add(Tr("Antigravity CLI 설치 안내", "Antigravity CLI Installation Guide"), Tr("agy CLI를 설치하고 로그인하면 Gemini 사용량을 함께 봅니다", "Install and sign in to agy CLI to view Gemini usage"), null, () => Launch.Open("https://antigravity.google/docs/getting-started"), null, filter);
        }
        if (collected is not null || agy is not null)
            SwitchRow(
                Tr("Claude · GPT 한도도 함께 표시", "Show Claude & GPT limits too"),
                Tr("끄면 Gemini 5시간·주간 한도만 봅니다. 켜면 카드에서 2줄씩 넘겨 함께 봅니다", "When off, shows only Gemini 5-hour and weekly limits. When on, switches 2 lines at a time inside the card"),
                s.GeminiThirdPartyUsage,
                v =>
                {
                    s.GeminiThirdPartyUsage = v;
                    UsageExport.Changed();
                    host.Window.Refresh(true);
                },
                filter);
        ApiKeyRows(filter);
        Header(Tr("사용량", "Usage"), T3Usage.On ? Tr("T3 Code에 연결한 계정은 T3의 사용량을 표시합니다", "Accounts connected to T3 Code show usage from T3") : null,
            ("T3 Code", () => GoGroup("ai", "T3 Code")));
        Tip(Tr("받을 때만 창 없이: Claude 약 470 MB 4초 · Codex 약 110 MB 1초 · Antigravity 약 170 MB 3초", "Headless only while fetching: Claude ~470 MB for 4s · Codex ~110 MB for 1s · Antigravity ~170 MB for 3s"));
        Choice(Tr("새로 받는 간격", "Refresh Interval"), Tr($"추가한 계정은 {AiUsage.ExtraMinutes}분마다 · 홈의 ↻는 모든 계정", $"Added accounts every {AiUsage.ExtraMinutes} min · ↻ on Home refreshes all accounts"),
            new[] { ("5", Tr("5분", "5 min")), ("10", Tr("10분", "10 min")) }, s.UsageMinutes == 5 ? "5" : "10", v =>
            {
                s.UsageMinutes = v == "5" ? 5 : 10;
                AiUsage.Schedule();
                UsageExport.Changed();
            }, filter);
        Choice(Tr("보여 줄 값", "Display Value"), Tr("쓴 만큼(32%) 또는 남은 만큼(68% 남음) · 막대도 같이 바뀝니다", "Used (32%) or Remaining (68% left) · Also updates the progress bar"),
            new[] { ("used", Tr("쓴 만큼", "Used")), ("left", Tr("남은 만큼", "Remaining")) }, s.UsageLeft ? "left" : "used", v =>
            {
                s.UsageLeft = v == "left";
                UsageExport.Changed();
                host.Window.Refresh(true);
            }, filter);
        UsageLogoRow(null, Tr("고른 아이콘 파일을 원래 색 또는 단색으로 · 홈 카드와 작업표시줄에 함께 씁니다", "Use the selected icon file in original color or monochrome · Shared by Home cards and the taskbar"), filter);
        More("usage", filter, new()
        {
            (s.ChatGptUsage != Defaults.ChatGptUsage, () =>
                Choice(Tr("ChatGPT 조회 방식", "ChatGPT Fetch Method"), s.ChatGptUsage == "light"
                        ? Tr("가벼운 방식: Codex 로그인으로 HTTPS 요청 1번 · CLI 실행 없음 · 공식 API가 아니라 바뀔 수 있음", "Lightweight: 1 HTTPS request via Codex sign-in · No CLI process · Unofficial API, subject to change")
                        : Tr("공식 CLI: 계정마다 Codex 실행 · 약 110 MB 1초", "Official CLI: Runs Codex per account · ~110 MB for 1s"),
                    new[] { ("cli", Tr("공식 CLI", "Official CLI")), ("light", Tr("가벼운 방식", "Lightweight")) }, s.ChatGptUsage == "light" ? "light" : "cli", v =>
                    {
                        s.ChatGptUsage = v;
                        _ = AiUsage.Refresh();
                        RebuildSoon();
                    }, filter)),
            (s.ExportUsage != Defaults.ExportUsage, () =>
            {
                SwitchRow(Tr("사용량 파일 내보내기", "Export Usage File"), Tr("다른 프로그램이 읽을 수 있게 퍼센트와 리셋 시각만 %LOCALAPPDATA%\\Bloom\\export\\ai-usage.json에 씁니다 (이메일 없음) · 홈 블록이 꺼져 있어도 조회가 돌아 Claude 약 470 MB 4초가 간격마다 듭니다", "Writes only percentages and reset times to %LOCALAPPDATA%\\Bloom\\export\\ai-usage.json for other apps (no email) · Fetches even when the Home block is off, using ~470 MB for 4s per interval for Claude"), s.ExportUsage, UsageExport.Set, filter);
            }),
            (s.AgyPath is not null, () =>
                Field(Tr("Antigravity CLI 경로", "Antigravity CLI Path"), Tr("비워 두면 기본 경로와 PATH에서 찾습니다", "Leave blank to search default locations and PATH"), s.AgyPath, "C:\\...\\agy.exe", v =>
                {
                    s.AgyPath = v.Length == 0 ? null : v;
                    _ = AiUsage.Refresh(all: false);
                }, filter, v => File.Exists(v) ? null : Tr("그 파일이 없습니다", "No such file"))),
            (false, () =>
                Add(Tr("가격표 고치기", "Edit Price Table"), Tr($"내장 가격({TokenPrices.Checked} 기준) 위에 덮어씀 · prices.json", $"Overrides built-in pricing (as of {TokenPrices.Checked}) · prices.json"), null, () =>
                {
                    TokenPrices.EnsureOverride();
                    Launch.Open(TokenPrices.OverridePath);
                }, null, filter)),
        });
    }

    /// An added account's line ends in its X (로그아웃), after the AI chat chip when it has one.
    private FrameworkElement SignOutEnd(TextBlock? chip, AiAccount a)
    {
        var end = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (chip is not null)
        {
            chip.VerticalAlignment = VerticalAlignment.Center;
            chip.Margin = new Thickness(0, 0, 8, 0);
            end.Children.Add(chip);
        }
        end.Children.Add(ToolUi.Button(G.Close, Tr("로그아웃", "Sign Out"), () => SignOut(a)));
        return end;
    }

    /// The account's sign-in terminal is open: said, and nothing else is done to the account until it closes.
    private bool TerminalOpen(AiAccount a)
    {
        if (!UsageLogin.Open(a)) return false;
        ConfirmWindow.Tell(Window.GetWindow(this), AiAccounts.Label(a), Tr("로그인 터미널이 열려 있습니다. 로그인을 마치거나 터미널을 닫으세요.", "The sign-in terminal is open. Complete sign-in or close the terminal."));
        return true;
    }

    /// The X and the menu's 로그아웃: asked once, then the account is off the list at once and its CLI signs it out behind
    /// (UsageLogin.SignOut); AI chat on it goes back to the default account.
    private void SignOut(AiAccount a)
    {
        if (TerminalOpen(a)) return;
        bool chat = AiAccounts.Chat(a.Kind).Id == a.Id;
        string what = Tr("이 계정에서 로그아웃하고 목록에서 뺍니다. 다시 쓰려면 계정을 새로 추가하세요.", "Sign out of this account and remove it from the list. To use it again, add the account anew.");
        if (chat) what += " " + Tr("AI 채팅은 기본 계정으로 돌아갑니다.", "AI Chat will revert to the default account.");
        if (ConfirmWindow.Ask(Window.GetWindow(this), AiAccounts.Label(a), what, (Tr("로그아웃", "Sign Out"), MessageBoxResult.Yes), (Tr("취소", "Cancel"), MessageBoxResult.No)) != MessageBoxResult.Yes) return;
        if (chat)
        {
            AiAccounts.UseForChat(a.Kind, AiAccounts.DefaultId(a.Kind));
            host.Chats.EndAll();
        }
        _ = UsageLogin.SignOut(a);
        AiUsage.Forget(a.Id);
        Build(lastFilter);
    }

    /// An account's choices: use it for AI chat, sign in again, hide it from the home or sign it out.
    private void AccountMenu(AiAccount a)
    {
        var owner = Window.GetWindow(this);
        if (TerminalOpen(a)) return;
        bool supportsChat = a.Kind is "claude" or "chatgpt";
        bool chat = supportsChat && AiAccounts.Chat(a.Kind).Id == a.Id;
        var choices = new List<(string, MessageBoxResult)>();
        if (supportsChat && !chat) choices.Add((Tr("AI 채팅에 사용", "Use for AI Chat"), MessageBoxResult.OK));
        choices.Add(a.IsDefault ? (a.Hidden ? Tr("홈에 표시", "Show on Home") : Tr("홈에서 숨기기", "Hide from Home"), MessageBoxResult.Yes) : (Tr("다시 로그인", "Sign In Again"), MessageBoxResult.Yes));
        if (!a.IsDefault) choices.Add((Tr("로그아웃", "Sign Out"), MessageBoxResult.No));
        choices.Add((Tr("닫기", "Close"), MessageBoxResult.Cancel));
        switch (ConfirmWindow.Ask(owner, AiAccounts.Label(a), a.IsDefault ? Tr("기본 계정", "Default account") : Tr("Bloom에서 추가한 계정", "Account added in Bloom"), choices.ToArray()))
        {
            case MessageBoxResult.OK:
                if (a.Kind == "chatgpt" && CodexAuth.Unsaved(a.Home))
                {
                    // Codex would start on the spent sign-in in auth.json
                    ConfirmWindow.Tell(owner, AiAccounts.Label(a), Tr("이 계정의 갱신된 로그인을 아직 저장하지 못했습니다. 잠시 후 다시 시도하세요.", "Could not save the refreshed sign-in for this account yet. Try again shortly."));
                    return;
                }
                AiAccounts.UseForChat(a.Kind, a.Id);
                Settings.Save();
                host.Chats.EndAll(); // the next message starts in the new account
                break;
            case MessageBoxResult.Yes when a.IsDefault:
                a.Hidden = !a.Hidden;
                Settings.Save();
                if (!a.Hidden) _ = AiUsage.Refresh(all: false); // its card comes back with today's numbers (a default account is in every look)
                else UsageExport.Changed();
                host.Window.Refresh(true);
                break;
            case MessageBoxResult.Yes:
                _ = SignIn(a);
                break;
            case MessageBoxResult.No:
                SignOut(a);
                return;
            default:
                return;
        }
        Build(lastFilter);
    }

    /// Runs the CLI's sign-in for an added account; the line under it follows, a failure is told.
    private async Task SignIn(AiAccount a)
    {
        string? error = await UsageLogin.Run(a); // the lines follow UsageLogin.Changed (SettingsView)
        Build(lastFilter);
        if (error is not null) ConfirmWindow.Tell(Window.GetWindow(this), AiAccounts.Label(a), error);
    }
}
