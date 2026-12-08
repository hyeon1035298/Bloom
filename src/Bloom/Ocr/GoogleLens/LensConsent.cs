using System.Windows;
using System.Windows.Controls;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.Ocr.GoogleLens;

/// What Bloom says the first time 번역 방식 is set to Google 렌즈: where the picture goes and why it may stop working.
/// Asked once; the answer 사용 is kept (Settings.LensConsent), 취소 leaves the way at AI.
internal static class LensConsent
{
    /// Room for the risks, as wide as a plain question's surface.
    private const double Width = 404;

    private static string Title => Tr("Google 렌즈로 번역", "Translate with Google Lens");

    private static string Body => Tr("번역 범위의 화면을 Google 렌즈로 보내 읽고 번역합니다. 쓰기 전에 아래 내용을 확인하세요.",
        "Sends the translation area to Google Lens to read and translate it. Check these points before using it.");

    private static string[] Risks =>
    [
        Tr("번역 범위의 화면 이미지가 Google로 전송됩니다.", "An image of the translation area is sent to Google."),
        Tr("Google이 공개한 방식이 아니며, Google 약관에서도 허용하지 않습니다.", "Google does not publicly offer this method, and its terms do not allow this use."),
        Tr("Google이 예고 없이 막을 수 있고, 자주 쓰면 IP가 잠시 차단될 수 있습니다.", "Google may stop this from working without notice, and frequent use can temporarily block your IP."),
        Tr("Google 계정에 로그인하지 않고 사용하며, 계정 정보는 함께 보내지 않습니다.", "It works without signing in to a Google account, and no account details are sent."),
    ];

    private static (string, MessageBoxResult)[] Choices =>
        [(Tr("Google 렌즈 사용", "Use Google Lens"), MessageBoxResult.Yes), (Tr("취소", "Cancel"), MessageBoxResult.Cancel)];

    /// True when Google Lens may be used: agreed before, or now.
    public static bool Ask(Window? owner)
    {
        if (Settings.Current.LensConsent) return true;
        if (ConfirmWindow.Ask(owner, Title, Body, List(), Width, Choices) != MessageBoxResult.Yes) return false;
        Settings.Current.LensConsent = true;
        Settings.Save();
        return true;
    }

    /// The risks one under another, each a line read in full.
    private static StackPanel List()
    {
        var sp = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        foreach (string risk in Risks)
        {
            var row = new Grid { Margin = new Thickness(0, 4, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(Theme.T("•", 13, Theme.P.TextFaint, Theme.Regular, false));
            var text = Theme.T(Hangul.KeepAll(risk), 13, Theme.P.TextDim, Theme.Regular, false);
            text.TextWrapping = TextWrapping.Wrap;
            Grid.SetColumn(text, 1);
            row.Children.Add(text);
            sp.Children.Add(row);
        }
        return sp;
    }

    /// QA: the question unshown, to be captured.
    internal static Window ForQa() => ConfirmWindow.ForQa(Title, Body, List(), Width, Choices);
}
