using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Bloom.Ai;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// 설정 > AI 계정: the account list and add rows, each account's menu (AI chat pick, hide/show, its name and icon, sign in, sign out),
/// the CLI sign-in, the API keys (SettingsView.ApiKeys), and the usage the home shows (how often, which value, how it looks;
/// folded: the ChatGPT checks, the usage file, the prices).
internal sealed partial class SettingsView
{
    private void PageAccounts(Settings s, string filter)
    {
        if (!Page("accounts", Tr("AI 계정", "AI Accounts"), G.Account, filter)) return;
        SetupGroup(filter);
        foreach (var (kind, title) in new[] { ("claude", "Claude"), ("chatgpt", "ChatGPT") })
        {
            Header(title, tip: kind == "claude" ? Tr("한도에 닿아도 계정은 자동으로 바뀌지 않습니다", "Accounts do not switch automatically when a limit is reached") : null);
            // the accounts are the user's data, not settings lines: collecting skips them (and leaves AiAccounts alone)
            foreach (var a in collected is null ? AiAccounts.All.Where(a => a.Kind == kind).ToList() : []) AccountRow(a, title, filter);
            Add(Tr($"{title} 계정 추가…", $"Add {title} Account…"), Hover(Tr("새 터미널에서 공식 로그인을 실행해 브라우저에서 로그인합니다", "Runs official sign-in in a new terminal and signs in with your browser")), null, () =>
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
        var (ready, agy) = Found("agy", s.AgyPath, AntigravityUsage.FindCli);
        if (!ready) Add("Gemini", PcWords.Checking, null, null, null, filter);
        else if (collected is null && agy is not null && AiAccounts.Find(AiAccounts.DefaultGemini) is { } gemini) AccountRow(gemini, "Gemini", filter);
        else
        {
            Add(Tr("Antigravity CLI 설치 안내", "Antigravity CLI Installation Guide"), Hover(Tr("agy CLI를 설치하고 로그인하면 Gemini 사용량을 함께 봅니다", "Install and sign in to agy CLI to view Gemini usage")), null, () => Launch.Open("https://antigravity.google/docs/getting-started"), null, filter);
        }
        ApiKeyRows(filter);
        Header(Tr("사용량", "Usage"), T3Usage.On ? Tr("T3 Code에 연결한 계정은 T3의 사용량을 표시합니다", "Accounts connected to T3 Code show usage from T3") : null,
            ("T3 Code", () => GoGroup("ai", "T3 Code")));
        Tip(Tr("받을 때만 창 없이 실행합니다 (Claude 약 470 MB 4초, Codex 약 110 MB 1초, Antigravity 약 170 MB 3초)", "Runs headless only while fetching (Claude ~470 MB for 4s, Codex ~110 MB for 1s, Antigravity ~170 MB for 3s)"));
        Choice(Tr("새로 받는 간격", "Refresh Interval"), Hover(Tr($"추가한 계정은 {AiUsage.ExtraMinutes}분마다, 홈의 ↻는 모든 계정을 새로 고칩니다", $"Added accounts refresh every {AiUsage.ExtraMinutes} min, and ↻ on Home refreshes all accounts")),
            new[] { ("5", Tr("5분", "5 min")), ("10", Tr("10분", "10 min")) }, s.UsageMinutes == 5 ? "5" : "10", v =>
            {
                s.UsageMinutes = v == "5" ? 5 : 10;
                AiUsage.Schedule();
                UsageExport.Changed();
            }, filter);
        Add(Tr("홈 사용량 모양과 배치", "Usage style and layout on Home"), null, null, () => GoGroup("theme", ThemeUsage), null, filter);
        if (collected is not null || agy is not null)
            SwitchRow(
                Tr("Gemini 카드에 Claude와 GPT 한도 표시", "Show Claude and GPT limits on the Gemini card"),
                Hover(Tr("끄면 Gemini 5시간, 주간 한도만 봅니다. 켜면 카드에서 2줄씩 넘겨 함께 봅니다", "When off, shows only Gemini 5-hour and weekly limits. When on, switches 2 lines at a time inside the card")),
                s.GeminiThirdPartyUsage,
                v =>
                {
                    s.GeminiThirdPartyUsage = v;
                    UsageExport.Changed();
                    host.Window.Refresh(true);
                },
                filter);
        More("usage", filter, new()
        {
            (s.ChatGptUsage != Defaults.ChatGptUsage, () =>
                Choice(Tr("ChatGPT 조회 방식", "ChatGPT Fetch Method"), s.ChatGptUsage == "light"
                        ? Hover(Tr("가벼운 방식은 Codex 로그인으로 HTTPS 요청을 1번 보냅니다. CLI 실행은 없으며 비공식 API라 바뀔 수 있습니다", "Lightweight mode sends 1 HTTPS request via Codex sign-in without running the CLI. Unofficial API, subject to change"), Tr("비공식 API라 바뀔 수 있습니다", "Unofficial API, may change"))
                        : Hover(Tr("공식 CLI 방식은 계정마다 Codex를 실행합니다 (약 110 MB, 1초)", "Official CLI runs Codex per account (~110 MB for 1s)"), Tr("계정마다 약 110 MB를 1초 동안 씁니다", "Uses about 110 MB for 1 second per account")),
                    new[] { ("cli", Tr("공식 CLI", "Official CLI")), ("light", Tr("가벼운 방식", "Lightweight")) }, s.ChatGptUsage == "light" ? "light" : "cli", v =>
                    {
                        s.ChatGptUsage = v;
                        _ = AiUsage.Refresh();
                        RebuildSoon();
                    }, filter)),
            (s.ExportUsage != Defaults.ExportUsage, () =>
            {
                SwitchRow(Tr("사용량 파일 내보내기", "Export Usage File"), Hover(Tr("다른 프로그램이 읽을 수 있게 퍼센트와 리셋 시각만 %LOCALAPPDATA%\\Bloom\\export\\ai-usage.json에 씁니다 (이메일 없음). 홈 블록이 꺼져 있어도 조회가 돌아 Claude 약 470 MB, 4초가 간격마다 듭니다", "Writes only percentages and reset times to %LOCALAPPDATA%\\Bloom\\export\\ai-usage.json for other apps (no email). Fetches even when the Home block is off, using ~470 MB for 4s per interval for Claude"), Tr("조회마다 Claude가 약 470 MB를 4초 동안 씁니다", "Claude uses about 470 MB for 4 seconds on each check")), s.ExportUsage, UsageExport.Set, filter);
            }),
            (s.AgyPath is not null, () =>
                Field(Tr("Antigravity CLI 경로", "Antigravity CLI Path"), Hover(Tr("비워 두면 기본 경로와 PATH에서 찾습니다", "Leave blank to search default locations and PATH")), s.AgyPath, "C:\\...\\agy.exe", v =>
                {
                    s.AgyPath = v.Length == 0 ? null : v;
                    _ = AiUsage.Refresh(all: false);
                }, filter, v => File.Exists(v) ? null : Tr("파일이 없습니다. 경로를 확인하세요.", "File not found. Check the path."))),
            (false, () =>
                Add(Tr("가격표 고치기", "Edit Price Table"), Hover(Tr($"내장 가격({TokenPrices.Checked} 기준) 위에 덮어씁니다 (prices.json)", $"Overrides built-in pricing as of {TokenPrices.Checked} (prices.json)")), null, () =>
                {
                    TokenPrices.EnsureOverride();
                    Launch.Open(TokenPrices.OverridePath);
                }, null, filter)),
        });
    }

    /// An account's logo before its name, and the seat it lies on.
    private const double AccountMark = 18, AccountSeat = 32;

    private string? naming; // the account whose display name is typed under its line
    private TextField? nameField; // where it is typed: the page drawn anew goes on with its words

    /// An account: its logo and its name, under it the one thing to know about it, at the end what it is used for.
    /// `title`: its AI, which the recording mode shows for its name.
    private void AccountRow(AiAccount a, string title, string filter)
    {
        var states = new List<string>();
        if (CanChat(a) && AiAccounts.Chat(a.Kind).Id == a.Id) states.Add(Tr("AI 채팅에 사용 중", "Used for AI Chat"));
        if (a.Hidden) states.Add(Tr("홈에서 숨김", "Hidden from Home"));
        nextAlso = Tr("아이콘", "Icon") + " " + Tr("표시 이름", "Display Name"); // its menu changes them
        MenuRow(Demo.On ? title : AiAccounts.Label(a), AccountFact(a), AiMark.Tile(a.Kind, AccountSeat, UsageIcons.Shown(a), AccountMark), states, end =>
        {
            if (!TerminalOpen(a)) OpenMenu(AccountChoices(a), end);
        }, filter);
        if (naming == a.Id) AccountNameLine(a, filter);
    }

    /// The account whose name is typed from now on; null: none.
    private void StartNaming(string? account) => (naming, nameField) = (account, null);

    /// The account's own words, typed under its line until they are applied or left with Esc.
    private void AccountNameLine(AiAccount a, string filter)
    {
        string kept = Demo.On ? "" : a.Alias ?? "";
        var was = nameField;
        bool typing = was is null || was.IsKeyboardFocusWithin;
        void Left()
        {
            StartNaming(null);
            RebuildSoon();
        }
        var field = nameField = new TextField(kept, Demo.On ? "" : a.Email ?? "", name: Tr("표시 이름", "Display Name")) { Done = Left };
        if (was is not null) field.Input.Text = was.Input.Text;
        field.Applied += v =>
        {
            if (v != kept)
            {
                AiUsage.Rename(a, v);
                host.Window.Refresh(true);
            }
            Left();
        };
        field.Loaded += (_, _) =>
        {
            if (typing) field.FocusBox();
            typing = false;
        };
        Add(Tr("표시 이름", "Display Name"), Hover(Engine.AccountNameHint(a)), field, field.FocusBox, null, filter);
    }

    /// The first that holds: a sign-in under way or missing, the mail where the name is the user's own words, whose
    /// sign-in it is.
    private static string AccountFact(AiAccount a) =>
        UsageLogin.Running == a.Id ? Tr("로그인 진행 중입니다. 열린 터미널에서 마치세요", "Sign-in in progress. Finish in the open terminal")
        : UsageLogin.Open(a) ? Tr("로그인 터미널이 열려 있습니다. 닫으면 계정을 바꿀 수 있습니다", "Sign-in terminal is open. Close it to switch accounts")
        : SignedOut(a) ? AiAccounts.NeedsSignIn(a, true)
        : !Demo.On && a.Alias is { Length: > 0 } && a.Email is { Length: > 0 } mail ? mail
        : !a.IsDefault ? Tr("Bloom에서 추가한 계정", "Account added in Bloom")
        : a.Kind switch
        {
            "chatgpt" => Tr("기본 계정 (Codex 로그인)", "Default account (Codex sign-in)"),
            "gemini" => Tr("기본 계정 (Antigravity CLI 로그인)", "Default account (Antigravity CLI sign-in)"),
            _ => Tr("기본 계정 (Claude Code 로그인)", "Default account (Claude Code sign-in)"),
        };

    private static bool SignedOut(AiAccount a) => !AiAccounts.SignedIn(a) || AiUsage.Failed(a.Id);

    /// AI chat can run on the account: it is one of an AI it knows accounts of, whose tool is on this PC.
    private bool CanChat(AiAccount a) => a.Kind is "claude" or "chatgpt" && host.Setup[a.Kind].State != SetupState.Missing;

    /// The account's sign-in terminal is open: said, and nothing else is done to the account until it closes.
    private bool TerminalOpen(AiAccount a)
    {
        if (!UsageLogin.Open(a)) return false;
        ConfirmWindow.Tell(Window.GetWindow(this), AiAccounts.Label(a), Tr("로그인 터미널이 열려 있습니다. 로그인을 마치거나 터미널을 닫으세요.", "The sign-in terminal is open. Complete sign-in or close the terminal."));
        return true;
    }

    /// The menu's 로그아웃: asked once, then the account is off the list at once and its CLI signs it out behind
    /// (UsageLogin.SignOut); AI chat on it goes back to the default account.
    private void SignOut(AiAccount a)
    {
        if (TerminalOpen(a)) return;
        bool chat = AiAccounts.Chat(a.Kind).Id == a.Id;
        string what = Tr("이 계정에서 로그아웃하고 목록에서 뺍니다. 다시 쓰려면 계정을 새로 추가하세요.", "Sign out of this account and remove it from the list. To use it again, add the account anew.");
        if (chat) what += " " + Tr("AI 채팅은 기본 계정으로 돌아갑니다.", "AI Chat will revert to the default account.");
        if (ConfirmWindow.Ask(Window.GetWindow(this), AiAccounts.Label(a), what, MessageBoxResult.No,
            (Tr("로그아웃", "Sign Out"), MessageBoxResult.Yes, ButtonTone.Plain), (Tr("취소", "Cancel"), MessageBoxResult.No, ButtonTone.Plain)) != MessageBoxResult.Yes) return;
        if (chat) AiAccounts.UseForChat(a.Kind, AiAccounts.DefaultId(a.Kind));
        host.Chats.EndOn(a.Id); // a conversation held on it runs there whichever account new chats use
        _ = UsageLogin.SignOut(a);
        AiUsage.Forget(a.Id);
        host.Chats.AccountsChanged();
        Build(lastFilter);
        _ = host.Setup.DetectAsync(); // its tool's line said it was signed in
    }

    /// What an account's menu offers now: AI chat on it, the home without a default one, its name and icon, its sign-in, and the
    /// way out for one added in Bloom.
    internal List<ActionItem> AccountChoices(AiAccount a)
    {
        bool chat = AiAccounts.Chat(a.Kind).Id == a.Id;
        var items = new List<ActionItem>();
        if (CanChat(a) && !chat) items.Add(new() { Title = Host.UseForChatText, Run = () => UseForChat(a) });
        if (a.IsDefault) items.Add(new() { Title = a.Hidden ? Tr("홈에 표시", "Show on Home") : Tr("홈에서 숨기기", "Hide from Home"), Run = () => ShowOnHome(a, a.Hidden) });
        items.Add(new()
        {
            Title = Tr("표시 이름 바꾸기", "Change display name"),
            Run = () =>
            {
                StartNaming(a.Id);
                RebuildSoon();
            },
        });
        items.Add(new() { Title = Tr("아이콘 바꾸기…", "Change Icon…"), Run = () => PickUsageIcon(a) });
        if (a.Icon is not null) items.Add(new() { Title = Tr("회사 로고로 되돌리기", "Use Provider Logo"), Run = () => ClearUsageIcon(a) });
        if (!a.IsDefault)
        {
            // the first thing to do on one that is signed out
            items.Insert(SignedOut(a) ? 0 : items.Count, new() { Title = Tr("다시 로그인", "Sign In Again"), Run = () => _ = SignIn(a) });
            items.Add(new());
            items.Add(new() { Title = Tr("로그아웃", "Sign Out"), Danger = true, Run = () => SignOut(a) });
        }
        else if (CanChat(a) && chat && SignedOut(a))
            items.Insert(0, new() { Title = Tr("로그인", "Sign In"), Note = Tr("Bloom에 계정 추가", "Adds an account to Bloom"), Run = () => _ = host.Setup.SignInAsync(a.Kind, a.Id) });
        return items;
    }

    private void UseForChat(AiAccount a)
    {
        if (a.Kind == "chatgpt" && CodexAuth.Unsaved(a.Home))
        {
            // Codex would start on the spent sign-in in auth.json
            ConfirmWindow.Tell(Window.GetWindow(this), AiAccounts.Label(a), Tr("이 계정의 갱신된 로그인을 아직 저장하지 못했습니다. 잠시 후 다시 시도하세요.", "Could not save the refreshed sign-in for this account yet. Try again shortly."));
            return;
        }
        AiAccounts.UseForChat(a.Kind, a.Id);
        Settings.Save();
        host.Chats.AccountsChanged();
        RebuildInPlace();
    }

    private void ShowOnHome(AiAccount a, bool on)
    {
        a.Hidden = !on;
        Settings.Save();
        if (on) _ = AiUsage.Refresh(all: false); // its card comes back with today's numbers (a default account is in every look)
        else UsageExport.Changed();
        host.Window.Refresh(true);
        RebuildInPlace();
    }

    /// Runs the CLI's sign-in for an added account; the line under it follows, a failure is told.
    private async Task SignIn(AiAccount a)
    {
        string? error = await UsageLogin.Run(a); // the lines follow UsageLogin.Changed (SettingsView)
        Build(lastFilter);
        if (error is not null) ConfirmWindow.Tell(Window.GetWindow(this), AiAccounts.Label(a), error);
    }
}
