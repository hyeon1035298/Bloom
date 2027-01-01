using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Core;

namespace Bloom.Ai;

/// The AIs a new chat can start on: the same ones the model picker lists, each on the model last used there.
internal static class ChatChoices
{
    /// Bloom's own: Claude and ChatGPT where an account is signed in, omp when it is on this PC, and each API with a key
    /// and models. The AI the chat is on is always one of them.
    public static List<ChatChoice> Own(ChatThread chat)
    {
        string now = SideOf(AiModels.Normalize(chat.Model));
        var list = new List<ChatChoice>();
        foreach (var side in ChatSides.All().GroupBy(s => s.Kind == "api" ? s.Key : s.Kind))
        {
            if (side.Key != now && !side.Any(s => s.Usable)) continue;
            string kind = side.First().Kind;
            string name = kind == "api" ? side.First().Title : ChatSides.KindName(kind);
            string? model = side.Key == now ? AiModels.Normalize(chat.Model) : kind == "api" ? ApiModelOf(side.Key) : AiModels.DefaultModel(kind);
            if (model is null) continue;
            string? account = kind is "claude" or "chatgpt" ? ChatSides.AccountOf(chat, kind).Id : null;
            list.Add(new ChatChoice(side.Key, name, kind is "claude" or "chatgpt" ? kind : null, model, ChatSides.Usage(account), side.Key == now));
        }
        return list;
    }

    /// T3's, for a chat T3 runs: every instance it lets one pick. `usage`: what is left of each, by its id.
    public static List<ChatChoice> OfT3(T3Catalog? catalog, ChatThread chat, string? lastPick, IReadOnlyList<T3Row> recent, IReadOnlyDictionary<string, SideUsage> usage)
    {
        string? now = AiModels.T3Parts(chat.Model)?.Instance;
        var list = new List<ChatChoice>();
        foreach (var provider in catalog?.Providers ?? [])
        {
            if (!provider.Selectable || provider.Models.Count == 0) continue;
            string model = provider.Instance == now ? chat.Model : LastOn(catalog!, provider, lastPick, recent);
            string? kind = T3Usage.KindOf(provider.Driver) ?? Ui.AiMark.KindOf(model);
            list.Add(new ChatChoice(provider.Instance, provider.Name, kind, model, usage.GetValueOrDefault(provider.Instance), provider.Instance == now));
        }
        return list;
    }

    /// The model last used on a T3 instance: the one last picked in Bloom, else its newest thread's, while T3 still offers
    /// it; else the first one it lists.
    private static string LastOn(T3Catalog catalog, T3Provider provider, string? lastPick, IReadOnlyList<T3Row> recent)
    {
        if (lastPick is not null && AiModels.T3Parts(lastPick) is { } pick && pick.Instance == provider.Instance && catalog.Find(pick.Instance, pick.Model) is not null) return lastPick;
        var row = recent.Where(r => r.Instance == provider.Instance && catalog.Find(r.Instance, r.Model) is not null).MaxBy(r => r.Updated);
        return AiModels.T3(provider.Instance, row?.Model ?? provider.Models[0].Id);
    }

    /// An API's model: the one set when it is this API's, else its first.
    private static string? ApiModelOf(string side)
    {
        string provider = side["api:".Length..];
        if (Settings.Current.ApiModel is { } set && AiModels.ApiParts(set)?.provider == provider && AiModels.ApiReady(set)) return set;
        return ApiCatalog.Models(provider) is { Count: > 0 } models ? AiModels.Api(provider, models[0].Id) : null;
    }

    private static string SideOf(string model) => AiModels.ApiParts(model) is { } api ? "api:" + api.provider : AiModels.Provider(model);
}
