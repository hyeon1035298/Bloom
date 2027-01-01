using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Bloom.Ai;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// What an account's limits are shown with wherever they are, on the home and in a chat: its mark, words, and the way back for
/// one that is signed out.
internal static class UsageParts
{
    /// The height of 다시 로그인.
    private const double ButtonHeight = 24;

    private const double SignSize = 13, SignPad = 9;

    public static FrameworkElement Mark(UsageSays says, double size) => UsageLogo.Mark(says.Logo, says.Letter, size);

    /// Secondary surfaces mirror the visible home card. An account hidden there stays hidden here.
    public static UsageSays[] Readings() =>
        Features.Shows("usage") && Home.Of("usage") is { On: true } widget
            ? [.. HomeViews.Say(Engine.OnCard(widget, AiUsage.Accounts)).Where(a => a.Page is not null).Take(4)]
            : [];

    /// What an account that is signed out says.
    public static string OutWords => Tr("로그인이 풀려 사용량을 받지 못했습니다", "Signed out. Could not fetch usage");

    /// Words of a card's line in a line box of one height, so that a number and the Korean beside it, whose font is
    /// taller, stand on one base line.
    public static TextBlock Words(string text, double size, Brush ink, double height, FontWeight? weight = null, bool ellipsis = true)
    {
        var t = Theme.T(text, size, ink, weight, ellipsis);
        Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular);
        t.LineHeight = height;
        t.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        return t;
    }

    /// 다시 로그인 on a signed-out card: an added account runs its CLI sign-in here (as 설정 > AI 계정 does), a default
    /// one is signed in from Claude Code or Codex itself, so it opens 설정 > AI 계정. `small`: a sign, its words in the tooltip.
    public static SmoothBorder SignInAgain(AiAccount account, Action? openAccounts, bool small = false)
    {
        var button = ToolUi.TextButton(Tr("다시 로그인", "Sign In Again"), () => { }, quiet: true);
        if (small) (button.Child, button.Padding, button.ToolTip) = (Theme.Glyph(G.Account, SignSize, Theme.P.Text), new Thickness(SignPad, 0, SignPad, 0), Tr("다시 로그인", "Sign In Again"));
        button.Height = ButtonHeight;
        button.MouseLeftButtonUp += async (_, _) =>
        {
            if (account.IsDefault || UsageLogin.Open(account)) // the default has no sign-in of Bloom's; an open terminal is the user's to finish
            {
                openAccounts?.Invoke();
                return;
            }
            var owner = Window.GetWindow(button);
            string? error = await UsageLogin.Run(account);
            if (error is not null) ConfirmWindow.Tell(owner, AiAccounts.Label(account), error);
        };
        return button;
    }
}
