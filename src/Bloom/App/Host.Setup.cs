using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

/// The installation of the AI tools as every screen sees it, and what follows one wherever it was started: the parts that
/// look for a tool look again, and a card says how it ended where no row in view does.
internal sealed partial class Host
{
    private bool setupFollowed;
    private readonly HashSet<string> settingUp = []; // the tools being installed or signed in now, by kind

    /// The tools' rows on the screens there are.
    internal readonly HashSet<SetupRow> SetupRows = [];

    /// QA: made-up rows in place of this PC's.
    internal AiSetup? SetupForQa;

    public AiSetup Setup
    {
        get
        {
            if (SetupForQa is { } made) return made;
            if (!setupFollowed)
            {
                setupFollowed = true;
                AiSetup.Shared.Changed += SetupChanged;
                _ = AiSetup.Shared.DetectAsync();
            }
            return AiSetup.Shared;
        }
    }

    /// Opens the page the tools are installed on; null while there is none to install.
    public Action? InstallTools => Setup.Tools.Any(t => t.State == SetupState.Missing) ? () => OpenSettings("accounts") : null;

    internal static string UseForChatText => Tr("AI 채팅에 사용", "Use for AI Chat");

    /// A tool that is signed in and that AI chat would not reach: it uses another account of the same kind, or an AI that
    /// is not on this PC. Which one the chat uses is the user's to say.
    internal bool OffersChat(SetupTool row)
    {
        if (row.State != SetupState.Ready) return false;
        string now = Settings.Current.AiProvider;
        bool other = row.AccountId is { } id && AiAccounts.Chat(row.Kind).Id != id;
        if (now == row.Kind) return other;
        return other && row.AccountId != row.Kind || now != "api" && Setup.Tools.Any(t => t.Kind == now && t.State == SetupState.Missing);
    }

    internal void UseForChat(SetupTool row)
    {
        if (row.AccountId is { } account && AiAccounts.Find(account)?.Kind != row.Kind)
        {
            OpenSettings("accounts");
            return;
        }
        ChatSides.Use(row.AccountId is { } id ? $"{row.Kind}:{id}" : row.Kind);
        Chats.AccountsChanged();
        settingsWindow?.ChatMoved();
    }

    private void StopSetup()
    {
        if (!setupFollowed) return;
        AiSetup.Shared.Changed -= SetupChanged;
        AiSetup.Shared.Shutdown();
    }

    private void SetupChanged(SetupTool row)
    {
        if (row.State is SetupState.Installing or SetupState.SigningIn) settingUp.Add(row.Kind);
        if (row.Busy || !settingUp.Remove(row.Kind) || Quitting) return;
        if (row.Path is not null)
        {
            AiUsage.Installed();
            if (row.Kind == "omp") OmpCatalog.Ensure();
            Chats.AccountsChanged();
            if (Window is { IsVisible: true }) Window.Refresh(true);
        }
        if (!SetupRows.Any(r => r.InView(row.Kind))) SetupCard(row);
    }

    /// A card stays up while another screen can change the tool, its account or what Retry would start.
    internal Task FollowSetupCard(SetupTool row)
    {
        if (!ReferenceEquals(Setup[row.Kind], row)) OpenSettings("accounts");
        else if (row.State == SetupState.Ready) UseForChat(row);
        else if (row.State is SetupState.NeedsSignIn or SetupState.Failed) return Setup.ActAsync(row.Kind);
        return Task.CompletedTask;
    }

    /// How an installation or a sign-in ended, with the one step that is next.
    private void SetupCard(SetupTool row)
    {
        switch (row.State)
        {
            case SetupState.NeedsSignIn:
                Notices.Result(true, row.Name, Tr("설치 완료", "Installed"), Tr("로그인하면 AI 채팅과 번역에 쓸 수 있습니다.", "Sign in to use it for AI chat and translation."),
                    row.ActionText, () => _ = FollowSetupCard(row));
                break;
            case SetupState.Ready:
                bool offer = OffersChat(row);
                Notices.Result(true, row.Name, Tr("사용 준비 완료", "Ready to use"), Tr("AI 채팅과 번역에 쓸 수 있습니다.", "It is ready for AI chat and translation."),
                    offer ? UseForChatText : Tr("설정 열기", "Open Settings"), offer ? () => _ = FollowSetupCard(row) : () => OpenSettings("accounts"));
                break;
            case SetupState.Failed:
                Notices.Result(false, row.Name, Tr("준비를 마치지 못했습니다", "Could not finish setup"), row.Message, row.ActionText,
                    () => _ = FollowSetupCard(row), () => OpenSettings("accounts"), keep: true);
                break;
        }
    }
}
