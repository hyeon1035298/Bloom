using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.App;

namespace Bloom.Ui;

/// A corner of a screen with notice cards on it, for 설정 › 작업 알림 while it is off: a finished turn, one waiting for an
/// approval and a limit running low, drawn as the real cards are (NoticeWindow.Sheet) with made-up words. A picture: it
/// takes no click and no key, and the cards never leave it.
internal static class NoticeStage
{
    /// The room round the cards and round the window behind them.
    private const double Edge = 14, Behind = 44;

    /// The width a card has with the room at its sides, whatever 설정's 크기 for the cards is.
    private const double CardRoom = 350;

    /// How far a card moves up into the room under the one above it.
    private const double Closer = 8;

    private const double WindowWide = 400, WindowTall = 250;

    /// The room beside the cards under which the window behind them is left out.
    private const double PaneLeast = 260;

    public static FrameworkElement Make()
    {
        var cards = new StackPanel();
        foreach (var n in Samples())
        {
            var sheet = NoticeWindow.Sheet(n);
            if (cards.Children.Count > 0) sheet.Margin = new Thickness(0, -Closer, 0, 0);
            cards.Children.Add(sheet);
        }
        var stack = new Viewbox { Width = CardRoom, Child = cards, Margin = new Thickness(0, Edge, Edge, Edge), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(stack, Dock.Right);
        var window = Pane();
        window.Margin = new Thickness(Behind, Edge, Behind / 2, Edge);
        var stage = new SmoothBorder
        {
            Background = Theme.P.ScreenDesk,
            CornerRadius = Radii.Raised,
            IsHitTestVisible = false,
            Child = new DockPanel { Children = { stack, window } },
        };
        stage.SizeChanged += (_, e) => window.Visibility = e.NewSize.Width < CardRoom + PaneLeast ? Visibility.Collapsed : Visibility.Visible;
        KeyboardNavigation.SetTabNavigation(stage, KeyboardNavigationMode.None);
        return stage;
    }

    private static Notice[] Samples()
    {
        static void Nothing() { }
        string took = Notices.Span(TimeSpan.FromMinutes(12)), reset = Notices.Span(TimeSpan.FromHours(52));
        return
        [
            new("done", "Codex", Tr("결제 모듈 테스트 추가", "Add payment module tests"), null, Sample: true, State: Tr("완료", "Done"), Time: Tr($"소요 시간 {took}", $"Duration: {took}")),
            new("waiting", "Claude Code", Tr("빌드 스크립트 정리", "Tidy the build script"), "npm run build",
                Buttons: [(Tr("거절", "Deny"), Nothing)], ActionText: Tr("허용", "Allow"), Action: Nothing, Sample: true, State: WaitTone.Approval),
            new("limit", "Claude", Tr("주간 한도 18% 남음", "18% of weekly limit remaining"), null, Sample: true, State: Tr("한도 임박", "Limit almost reached"), Time: Tr($"{reset} 뒤 초기화", $"Resets in {reset}")),
        ];
    }

    /// What is worked in meanwhile: a window with lines for its words. It gives way where there is little room.
    private static FrameworkElement Pane()
    {
        var words = new StackPanel { Margin = new Thickness(16, 22, 16, 16) };
        foreach (var (wide, under) in new[] { (120.0, 23.0), (330, 13), (290, 13), (310, 27), (180, 0) })
            words.Children.Add(new SmoothBorder
            {
                Height = 7,
                CornerRadius = new CornerRadius(3.5),
                Background = Theme.P.PaneMark,
                Width = wide,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 0, 0, under),
            });
        return new SmoothBorder
        {
            MaxWidth = WindowWide,
            MaxHeight = WindowTall,
            Background = Theme.P.PaneBody,
            BorderBrush = Theme.P.PaneLine,
            BorderThickness = new Thickness(1),
            CornerRadius = Radii.Raised,
            Child = words,
        };
    }
}
