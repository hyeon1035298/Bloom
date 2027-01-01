using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Bloom.Core;

/// One account whose plan usage the home shows: Claude Code's or Codex's own sign-in in one folder
/// (CLAUDE_CONFIG_DIR / CODEX_HOME). Home null = the CLI's own default folder (~\.claude, ~\.codex).
internal sealed class AiAccount
{
    public string Id { get; set; } = "";
    public string Kind { get; set; } = "claude"; // claude | chatgpt
    public string? Home { get; set; } // a folder Bloom made for this sign-in (Local\accounts\<id>); null = the default one
    public string? Email { get; set; } // last seen, for the card and the list (never sent anywhere)
    public string? Alias { get; set; } // the user's own words for it, shown instead of the e-mail (홈 편집 ✎); null = the e-mail
    public bool Hidden { get; set; } // a default account the user took off the home
    public string? Icon { get; set; } // a logo file the user picked (설정 > AI 계정), Bloom's own copy in Local\usage-icons; null = none
    public string? Bar { get; set; } // the limit the taskbar shows for it (a key of the usage file's limits); null = the week

    public bool IsDefault => Home is null;
}

/// The accounts in Settings.AiAccounts, in the home's card order (Order): the defaults come first until the
/// user moves them, and are kept even when empty. Each added account is a folder of its own; Bloom never reads a Claude
/// login, only Claude Code does.
internal static class AiAccounts
{
    public const string DefaultClaude = "claude", DefaultChatGpt = "chatgpt", DefaultGemini = "gemini";

    public static List<AiAccount> All
    {
        get
        {
            var list = Settings.Current.AiAccounts;
            int insertAt = 0;
            foreach (var (id, kind) in new[] { (DefaultClaude, "claude"), (DefaultChatGpt, "chatgpt"), (DefaultGemini, "gemini") })
            {
                if (!list.Exists(a => a.Id == id)) list.Insert(Math.Min(insertAt, list.Count), new AiAccount { Id = id, Kind = kind });
                insertAt++;
            }
            return list;
        }
    }

    public static AiAccount? Find(string id) => All.Find(a => a.Id == id);

    /// The accounts `ids` stand in this order from now on (a card dragged on the home, 홈 편집 ‹ ›) and the settings are saved.
    /// They share the places they have: the others, hidden or not asked yet, keep theirs.
    public static void Order(IReadOnlyList<string> ids)
    {
        var list = All;
        AiAccount[] known = [.. ids.Select(Find).OfType<AiAccount>()];
        int[] places = [.. known.Select(a => list.IndexOf(a)).Order()];
        for (int i = 0; i < places.Length; i++) list[places[i]] = known[i];
        Settings.Save();
    }

    /// The folder of a new sign-in (made empty; the CLI's login fills it).
    public static AiAccount Add(string kind)
    {
        string id = kind + "-" + Guid.NewGuid().ToString("N")[..8];
        string home = Paths.InLocal(Path.Combine("accounts", id, ".keep"));
        File.WriteAllText(home, "");
        var a = new AiAccount { Id = id, Kind = kind, Home = Path.GetDirectoryName(home)! };
        Settings.Current.AiAccounts.Add(a);
        Settings.Save();
        return a;
    }

    /// An added account leaves the list (a default one can only be hidden) → its folder, for UsageLogin.SignOut to sign out
    /// of and recycle; null when there is none of Bloom's to touch.
    public static string? Remove(AiAccount a)
    {
        if (a.IsDefault) return null;
        Settings.Current.AiAccounts.Remove(a);
        Settings.Save();
        return a.Home is { } home && IsOurs(home) && Directory.Exists(home) ? home : null;
    }

    /// A signed-out account's folder (what Remove gave) goes to the Recycle Bin.
    public static void Recycle(string home)
    {
        if (!Native.ShellFiles.Recycle(home, IntPtr.Zero)) Log.Write("ai account: folder not recycled — " + home);
    }

    /// Only a folder right inside Local\accounts goes to the Recycle Bin (a hand-edited settings file can't point it elsewhere).
    private static bool IsOurs(string home)
    {
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(Paths.Local, "accounts")));
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(home));
        return string.Equals(Path.GetDirectoryName(full), root, StringComparison.OrdinalIgnoreCase);
    }

    /// An added folder holds a sign-in (only that the CLI wrote its file; the file is never opened here). A default
    /// account is taken as signed in: its CLI says otherwise when asked.
    public static bool SignedIn(AiAccount a) => SignInFile(a) is not { } file || File.Exists(file);

    /// The file the CLI writes when an added account signs in (null for a default account).
    public static string? SignInFile(AiAccount a) => a.Home is { } home ? Path.Combine(home, a.Kind == "chatgpt" ? "auth.json" : ".credentials.json") : null;

    /// What a signed-out account needs, in words: an added one signs in again from 설정 > AI 계정, a default one in its
    /// own CLI (Bloom never signs those in). `here`: said on the 설정 page itself.
    public static string NeedsSignIn(AiAccount a, bool here) => a.IsDefault
        ? a.Kind switch
        {
            "chatgpt" => Tr("로그인이 필요합니다. Codex에서 로그인하세요", "Sign-in required. Sign in to Codex"),
            "gemini" => Tr("로그인이 필요합니다. agy에서 로그인하세요", "Sign-in required. Sign in to Antigravity CLI"),
            _ => Tr("로그인이 필요합니다. Claude Code에서 로그인하세요", "Sign-in required. Sign in to Claude Code"),
        }
        : here ? Tr("로그인이 필요합니다. 클릭해서 다시 로그인하세요", "Sign-in required. Click to sign in again") : SignInSettings;

    public static string SignInSettings => Tr("로그인이 필요합니다. 설정 > AI 계정", "Sign-in required, Settings > AI accounts");

    /// The account's name in 설정 and its dialogs: the user's own words, the e-mail, or the kind until the first look.
    public static string Label(AiAccount a) => a.Alias is { Length: > 0 } n ? n : a.Email is { Length: > 0 } e ? e : a.Kind switch
    {
        "chatgpt" => "ChatGPT",
        "gemini" => "Gemini",
        _ => "Claude",
    };

    /// The account of `kind` whose folder `home` is (null: the CLI's own, the default account).
    public static AiAccount Of(string kind, string? home) => All.Find(a => a.Kind == kind && a.Home == home) ?? Find(DefaultId(kind))!;

    /// The account new AI chats, Bloom Lens and translation use for `kind` (picked in 설정 > AI 사용량; the default one when
    /// the pick is gone). Only ever the user's pick: nothing switches accounts on its own. A conversation asks
    /// ChatSides.AccountOf, as it stays in the account it was held on.
    public static AiAccount Chat(string kind)
    {
        string id = kind == "chatgpt" ? Settings.Current.GptChatAccount : Settings.Current.ClaudeChatAccount;
        return Find(id) is { } a && a.Kind == kind ? a : Find(DefaultId(kind))!;
    }

    /// Picks the account for AI chat; the caller saves the settings.
    public static void UseForChat(string kind, string id)
    {
        if (kind == "chatgpt") Settings.Current.GptChatAccount = id;
        else Settings.Current.ClaudeChatAccount = id;
    }

    public static string DefaultId(string kind) => kind switch
    {
        "chatgpt" => DefaultChatGpt,
        "gemini" => DefaultGemini,
        _ => DefaultClaude,
    };

    /// The folder a CLI for `kind` gets as CLAUDE_CONFIG_DIR / CODEX_HOME; null = its own default.
    public static string? ChatHome(string kind) => Chat(kind).Home;

    /// Points a CLI's process at an account's folder after Cli.CleanEnvironment; null leaves the CLI's own default
    /// (including the user's environment, which CleanEnvironment keeps).
    public static void UseHome(System.Diagnostics.ProcessStartInfo psi, string kind, string? home)
    {
        if (home is not null) psi.Environment[kind == "chatgpt" ? "CODEX_HOME" : "CLAUDE_CONFIG_DIR"] = home;
    }
}
