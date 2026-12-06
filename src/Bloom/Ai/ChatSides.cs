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
        if (OmpCli.FindCli() is not null) list.Add(new ChatSide("omp", "omp", null, "omp", null, true, null));
        foreach (var p in ApiProviders.All.Where(p => ApiKeys.Has(p.Id)))
            list.Add(new ChatSide("api:" + p.Id, "api", null, p.Name, Tr("API 키", "API key"), ApiCatalog.Models(p.Id).Count > 0, null));
        return list;
    }

    /// The side a chat runs on. A chat whose session lives in an account keeps that account; an unstarted one shows the
    /// account a new chat of its kind would take.
    public static string KeyOf(ChatThread t)
    {
        string model = AiModels.Normalize(t.Model);
        string kind = AiModels.Provider(model);
        return kind switch
        {
            "claude" or "chatgpt" => kind + ":" + (t.SessionId is not null && t.SessionProvider is var p && (p ?? "claude") == kind ? t.SessionAccount ?? AiAccounts.DefaultId(kind) : AiAccounts.Chat(kind).Id),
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
        return AiModels.All().Where(m => AiModels.Provider(m) == kind && (kind != "api" || AiModels.ApiParts(m)?.provider == rest)).ToList();
    }

    /// The usage line of an account the home has numbers for: the limit its taskbar shows (the week by default), what is
    /// left of it, and when it starts again. Null before the first look or for a side with no plan.
    public static (double Left, DateTime? Resets, string? Plan)? Usage(string? accountId)
    {
        if (accountId is null || AiAccounts.Find(accountId) is not { } a) return null;
        if (AiUsage.Accounts.Find(c => c.Id == accountId) is not { } card || UsageExport.BarLimit(card, a) is not { } limit) return null;
        return (Math.Clamp(100 - limit.Percent, 0, 100), limit.Resets, card.Plan);
    }

    public static string KindName(string kind) => kind switch { "chatgpt" => "ChatGPT", "omp" => "omp", "api" => "API", _ => "Claude" };

    /// An account's line under its name: its plan and when its limit starts again ("Max · 금 09:00 초기화").
    private static string? Plan(AiAccount a)
    {
        if (Usage(a.Id) is not { } u) return a.IsDefault ? Tr("기본 계정", "Default account") : null;
        string? reset = u.Resets is { } r ? ResetText(r) : null;
        return string.Join(" · ", new[] { u.Plan, reset }.Where(x => x is { Length: > 0 }));
    }

    /// "오늘 21:00 초기화", "금 09:00 초기화", or the date when it is more than a week away.
    public static string ResetText(DateTime r)
    {
        string day = r.Date == DateTime.Today ? Tr("오늘", "Today") : r.Date == DateTime.Today.AddDays(1) ? Tr("내일", "Tomorrow")
            : r.Date < DateTime.Today.AddDays(7) ? r.ToString("ddd", System.Globalization.CultureInfo.CurrentUICulture) : r.ToString("M/d");
        return Tr($"{day} {r:HH:mm} 초기화", $"Resets {day} {r:HH:mm}");
    }
}
