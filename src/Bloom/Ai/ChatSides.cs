using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Core;

namespace Bloom.Ai;

/// One choice in the AI chat window's account list (the chip at the bottom left): a Claude or ChatGPT account, omp, or
/// an API provider with a key. `Key` is "claude:<account id>", "chatgpt:<account id>", "omp" or "api:<provider id>".
internal sealed record ChatSide(string Key, string Kind, string? AccountId, string Title, string? Sub, bool Usable, string? Logo);

/// Which account and provider a chat runs on, as the chat window's chip shows and picks it. A pick changes the same
/// settings the rest of Bloom reads (AiProvider, ClaudeChatAccount, GptChatAccount, ApiModel), so new chats, Bloom Lens
/// and translation follow it; nothing switches accounts on its own.
internal static class ChatSides
{
    /// Every account and provider, in the list's order: Claude's accounts, ChatGPT's, omp (when it is on this PC), then
    /// each API provider that has a key. Hidden accounts are listed too: hiding is about the home only.
    public static List<ChatSide> All()
    {
        var list = new List<ChatSide>();
        foreach (string kind in new[] { "claude", "chatgpt" })
            foreach (var a in AiAccounts.All.Where(a => a.Kind == kind))
            {
                bool usable = AiAccounts.SignedIn(a) && !AiUsage.Failed(a.Id);
                list.Add(new ChatSide(kind + ":" + a.Id, kind, a.Id, Demo.On ? KindName(kind) : AiAccounts.Label(a), usable ? Plan(a) : AiAccounts.NeedsSignIn(a, false), usable, UsageIcons.Shown(a)));
            }
        if (!Demo.On && OmpCli.FindCli() is not null) list.Add(new ChatSide("omp", "omp", null, "omp", null, true, null));
        foreach (var p in ApiProviders.All.Where(p => ApiKeys.Has(p.Id)))
            list.Add(new ChatSide("api:" + p.Id, "api", null, p.Name, Tr("API 키", "API key"), ApiCatalog.Models(p.Id).Count > 0, null));
        return list;
    }

    /// The account a chat goes on with on the side of `kind`: the one place that decides it, asked by what is shown (the
    /// chip, its usage, the models and levels) and by what runs (Chats' pre-start, session and resume). A message on its
    /// way keeps the account it was sent on, and a conversation the one it was held on, while that one is added and signed
    /// in. Otherwise (a new chat, or an account that signed out or left) it is the one picked for AI chat.
    public static AiAccount AccountOf(ChatThread? t, string kind) =>
        t is null ? AiAccounts.Chat(kind)
        : Usable(t.Busy ? t.Messages[^1].Account : null, kind)
          ?? Usable((t.SessionProvider ?? "claude") == kind ? t.SessionAccount ?? (t.SessionId is null ? null : AiAccounts.DefaultId(kind)) : null, kind)
          ?? AiAccounts.Chat(kind);

    /// The account `t` runs `model` on (one with no accounts of Bloom's, as omp or an API, makes no use of it).
    public static AiAccount AccountFor(ChatThread? t, string model) => AccountOf(t, AiModels.Provider(model));

    private static AiAccount? Usable(string? id, string kind) =>
        id is not null && AiAccounts.Find(id) is { } a && a.Kind == kind && SignedIn(a) ? a : null;

    /// How long a look at an added account's sign-in file stands: every key typed and every repaint asks.
    private const int SignInStandsMs = 1000;
    private static readonly Dictionary<string, (long At, bool In)> looks = new(); // UI thread; by account id

    private static bool SignedIn(AiAccount a)
    {
        if (a.IsDefault) return AiAccounts.SignedIn(a); // no file to look for
        long now = Environment.TickCount64;
        if (!looks.TryGetValue(a.Id, out var look) || now - look.At > SignInStandsMs) looks[a.Id] = look = (now, AiAccounts.SignedIn(a));
        return look.In;
    }

    /// The side a chat runs on.
    public static string KeyOf(ChatThread t)
    {
        string model = AiModels.Normalize(t.Model);
        string kind = AiModels.Provider(model);
        return kind switch
        {
            "claude" or "chatgpt" => kind + ":" + AccountOf(t, kind).Id,
            "api" => "api:" + (AiModels.ApiParts(model)?.provider ?? ""),
            _ => kind,
        };
    }

    public static ChatSide? Find(string key) => All().Find(s => s.Key == key);

    /// Makes `key` the side new chats use: the settings' side, the account AI chat (and Lens, translation) uses for its
    /// kind, an API provider's model. Returns the model a chat on it starts with. The caller saves nothing: this saves.
    public static string Use(string key)
    {
        var s = Settings.Current;
        int colon = key.IndexOf(':');
        string kind = colon < 0 ? key : key[..colon], rest = colon < 0 ? "" : key[(colon + 1)..];
        s.AiProvider = kind;
        if (kind is "claude" or "chatgpt") AiAccounts.UseForChat(kind, rest);
        else if (kind == "api" && !(s.ApiModel is { } m && AiModels.ApiParts(m)?.provider == rest))
            s.ApiModel = ApiCatalog.Models(rest) is { Count: > 0 } models ? AiModels.Api(rest, models[0].Id) : s.ApiModel;
        Settings.Save();
        return AiModels.DefaultModel();
    }

    /// The models a chat on this side can pick (its chip's list): only its own provider's, and an API provider's only.
    public static List<string> Models(string key)
    {
        int colon = key.IndexOf(':');
        string kind = colon < 0 ? key : key[..colon], rest = colon < 0 ? "" : key[(colon + 1)..];
        if (kind == "claude") return AiModels.Claude(AiAccounts.Find(rest)); // that account's own list
        if (kind == "chatgpt") return GptCatalog.Of(AiAccounts.Find(rest)).Select(m => AiModels.Gpt(m.Slug)).ToList();
        return AiModels.All().Where(m => AiModels.Provider(m) == kind && (kind != "api" || AiModels.ApiParts(m)?.provider == rest)).ToList();
    }

    /// The usage line of an account the home has numbers for: the limit its taskbar shows (the week by default), what is
    /// left of it, and when it starts again. Null before the first look or for a side with no plan.
    public static SideUsage? Usage(string? accountId)
    {
        if (accountId is null || AiAccounts.Find(accountId) is not { } a) return null;
        if (AiUsage.Accounts.Find(c => c.Id == accountId) is not { } card || UsageExport.BarLimit(card, a) is not { } limit) return null;
        return SideUsage.Of(limit, card);
    }

    public static string KindName(string kind) => kind switch { "chatgpt" => "ChatGPT", "omp" => "omp", "api" => "API", _ => "Claude" };

    /// An account's line under its name: its plan and when its limit starts again ("Max · 금 09:00 초기화").
    private static string? Plan(AiAccount a)
    {
        if (Usage(a.Id) is not { } u) return a.IsDefault ? Tr("기본 계정", "Default account") : null;
        string? reset = u.Resets is { } r ? ResetText(r) : null;
        return string.Join(", ", new[] { u.Plan, reset }.Where(x => x is { Length: > 0 }));
    }

    /// "오늘 21:00 초기화", "금 09:00 초기화", or the date when it is more than a week away.
    public static string ResetText(DateTime r)
    {
        string day = r.Date == DateTime.Today ? Tr("오늘", "Today") : r.Date == DateTime.Today.AddDays(1) ? Tr("내일", "Tomorrow")
            : r.Date < DateTime.Today.AddDays(7) ? r.ToString("ddd", System.Globalization.CultureInfo.CurrentUICulture) : r.ToString("M/d");
        return Tr($"{day} {r:HH:mm} 초기화", $"Resets {day} {r:HH:mm}");
    }
}
