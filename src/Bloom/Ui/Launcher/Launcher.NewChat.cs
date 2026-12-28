using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Bloom.Ai;
using Bloom.App;
using Bloom.Core;

namespace Bloom.Ui;

/// Quick AI's new conversation says what each AI account has left (AccountCells), so that one can pick before asking. It
/// shows what Bloom knows already and asks nobody: the numbers come with AiUsage's own looks (DataChanged).
internal sealed partial class Launcher
{
    /// What the cells say now, to tell when they are to be made again.
    private string newChatShown = "";

    /// T3's instance of each account (PickerUsage.T3Instances), for a conversation T3 runs, and when it was read.
    private Dictionary<string, string> t3InstanceOf = [];
    private DateTime t3InstancesRead;
    private static readonly TimeSpan T3InstancesAge = TimeSpan.FromMinutes(1);

    /// The numbers, the time or the AI may have changed: the empty page is drawn again where it says something else now.
    private void PaintNewChat()
    {
        if (Mode != Mode.Chat || attachedImage is not null || thread is not { Messages.Count: 0 } t) return; // a picture stands there instead
        if (KeyOf(AccountsLeft(t)) != newChatShown) chat.Show(t);
    }

    private static string KeyOf(List<AccountLeft> accounts) => string.Join('\u001e', accounts.Select(a => a.Key));

    /// Under the empty page's words (ChatView.EmptyFoot); null while no account has told its limits.
    private FrameworkElement? NewChatFoot(ChatThread t)
    {
        var accounts = AccountsLeft(t);
        newChatShown = KeyOf(accounts);
        return accounts.Count == 0 ? null : AccountCells.Of(accounts, a => PickAccount(t, a));
    }

    private List<AccountLeft> AccountsLeft(ChatThread t)
    {
        var known = AiUsage.Accounts;
        if (known.Count == 0) return [];
        string model = AiModels.Normalize(t.Model);
        if (!AiModels.IsT3(model))
        {
            string now = ChatSides.KeyOf(t);
            return AccountLeft.Of(known, a => SideKey(a) == now, a => a.Kind is "claude" or "chatgpt" && AiAccounts.SignedIn(a), DateTime.Now);
        }
        ReadT3Instances();
        string? instance = AiModels.T3Parts(model)?.Instance;
        return AccountLeft.Of(known, a => instance is not null && t3InstanceOf.GetValueOrDefault(a.Id) == instance,
            a => t.T3 is null && a.Kind is "claude" or "chatgpt" && t3InstanceOf.ContainsKey(a.Id), DateTime.Now);
    }

    private static string SideKey(AiAccount a) => a.Kind + ":" + a.Id;

    /// From T3's files on this PC, once a minute at most, as such a conversation is looked at.
    private async void ReadT3Instances()
    {
        if (DateTime.UtcNow - t3InstancesRead < T3InstancesAge) return;
        t3InstancesRead = DateTime.UtcNow;
        t3InstanceOf = await PickerUsage.T3Instances();
        if (!Dispatcher.HasShutdownStarted) PaintNewChat();
    }

    /// A cell pressed: the conversation goes on that account, as the chat window's list of accounts puts it there. What is
    /// typed stays.
    private void PickAccount(ChatThread t, AccountLeft picked)
    {
        if (!picked.Chosen && AiAccounts.Find(picked.Says.Id) is { } account)
        {
            if (!AiModels.IsT3(t.Model)) UseAccount(picked, ChatSides.Use(SideKey(account)));
            else if (t3InstanceOf.TryGetValue(account.Id, out string? instance)) PickInstance(t, picked, instance);
        }
        FocusBox();
    }

    /// The same for one T3 runs: the model last used on that instance, or the list of models where T3 does not offer it.
    private async void PickInstance(ChatThread t, AccountLeft picked, string instance)
    {
        var t3 = host.Chats.T3;
        try
        {
            var catalog = await t3.AccountCatalog();
            if (!IsShowing || Mode != Mode.Chat || !ReferenceEquals(t, thread) || t.Messages.Count > 0) return;
            if (ChatChoices.OfT3(catalog, t, Settings.Current.T3Pick, t3.Rows, new Dictionary<string, SideUsage>()).Find(c => c.Key == instance) is { } choice) UseAccount(picked, choice.Model);
            else PickModel();
        }
        catch (OperationCanceledException) { } // Bloom is closing
    }

    /// The conversation goes on with `model`, and it is the account that is said: the model may be the one it was on.
    private void UseAccount(AccountLeft picked, string model)
    {
        SetModel(model);
        ShowToast(Tr($"{picked.Name} 사용 중", $"Using {picked.Name}"));
    }
}
