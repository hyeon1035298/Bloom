using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;
using Bloom.Ui.Board;

namespace Bloom.App;

/// --demo --qa-set waitcards: sample requests only. No session watcher, real screen, sound or clipboard.
internal static partial class Captures
{
    private static async Task WaitCardScreens(Host host, Launcher w, string dir)
    {
        if (!Demo.On) throw new InvalidOperationException("The waitcards set needs --demo.");
        var s = Settings.Current;
        var was = (s.UiStyle, s.Theme, s.NoticeSize, s.Notices, Notices.Quiet, Launch.SetClipboard);
        s.Notices = false;
        s.NoticeSize = "m";
        Notices.Quiet = true;
        Launch.SetClipboard = _ => { };
        var settings = new SettingsWindow(host) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false };
        try
        {
            settings.Show();
            var state = new BoardUiState(host.Boards, host.Boards.Create("Samples").Id);
            foreach (var (style, theme) in DrawnLooks)
            {
                s.Theme = theme;
                SettingEffects.UiStyle(style);
                string path = Path.Combine(dir, $"{Lang.Code}-{style}-{theme}-");
                settings.Page("launcher");
                settings.GroupForQa(Tr("홈 블록", "Home Blocks"));
                for (int i = 0; i < 40 && !settings.ViewForQa.HomePictureDoneForQa; i++) await Task.Delay(50);
                await SaveSettings(settings, path + "settings.png");
                settings.Page("notices");
                await Task.Delay(300);
                await SaveSettings(settings, path + "stage.png");

                var by = new WaitTone("sonnet", DateTimeOffset.Now.AddMinutes(-2).ToUnixTimeMilliseconds());
                var question = new QuestionCard(new CardQuestions(ChatQuestion().Items, _ => { }), by);
                question.Pick(1);
                var ask = new ToolAsk("qa", "Bash", "{}", Tr("다운로드 폴더 정리", "Tidy the downloads folder")) { Detail = "Move-Item ./Draft/*.pdf ./Archive" };
                var chat = new StackPanel { Width = 856 };
                chat.Children.Add(question);
                chat.Children.Add(AskCard.Make(ask, by, (_, _) => { }));
                chat.Children.Add(ApprovalCard.Make(new AnswerWork { Asked = "npm run build", AsksCommand = true }, by, false, () => { }));
                foreach (FrameworkElement part in chat.Children) part.Margin = new Thickness(0, 0, 0, 16);
                SaveFloatSheet(path + "chat.png", chat);

                var narrow = new StackPanel { Width = 362 };
                narrow.Children.Add(new QuestionCard(new CardQuestions(ChatQuestions().Items, _ => { }), by));
                var approval = AskCard.Make(ask, by, (_, _) => { });
                approval.Margin = new Thickness(0, WideAnswer.CardAbove, 0, 0);
                narrow.Children.Add(approval);
                SaveFloatSheet(path + "narrow.png", narrow);

                var alarm = new AlarmWindow(new TimerEntry { Kind = "reminder", Label = Tr("빨래 확인", "Check the laundry"), Due = DateTimeOffset.Now.ToUnixTimeMilliseconds() }, _ => { }, false);
                var bell = (FrameworkElement)alarm.Content;
                alarm.Content = null;
                alarm.Close();
                using var board = new BoardNoticeStack(state);
                board.Show(new BoardNotice("qa", G.Account, Tr("참가 요청", "Join request"), "Sample",
                    [new(Tr("수락", "Approve"), true, true, () => { }), new(Tr("거절", "Reject"), false, true, () => { })], null));
                var start = new Notice("start", "Claude Code", Tr("빌드 스크립트 정리", "Tidy the build script"), null, Badge: "T3", State: Tr("진행 중", "In progress"),
                    Reply: _ => Task.FromResult((true, "")), Buttons: [(Tr("정지", "Stop"), () => { }), (Tr("T3에서 열기", "Open in T3"), () => { })]);
                var follow = NoticeWindow.Sheet(start);
                Find<TextBox>(follow)!.Text = "npm test";
                var yes = new Notice("waiting", "Claude Code", "Bash", null, Body: "npm run build", State: WaitTone.Approval,
                    ActionText: Tr("허용", "Allow"), Action: () => { }, Buttons: [(Tr("터미널에서 답하기", "Answer in Terminal"), () => { }), (Tr("거절", "Deny"), () => { })]);
                var first = NoticeWindow.Sheet(SampleQuestion());
                var second = NoticeWindow.Sheet(SampleQuestion());
                foreach (var page in new[] { first, second })
                {
                    page.Measure(new Size(350, double.PositiveInfinity));
                    LayOut(page, page.DesiredSize);
                    Find<QuestionPart>(page)!.Pick(0);
                }
                var next = AllIn<InvokeBorder>(Find<QuestionPart>(second)!).Single(b => b is not OptionCard);
                ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(next).GetPattern(PatternInterface.Invoke)!).Invoke();
                await second.Dispatcher.InvokeAsync(() => Find<QuestionPart>(second)!.Pick(1), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                SaveFloatSheet(path + "requests.png", new StackPanel { Children = { first, second } },
                    new StackPanel { Children = { follow, NoticeWindow.Sheet(yes), bell, board } });

                var poster = MadeUpCapture(520, 244);
                var shot = Shot(poster, dir);
                var dates = Tr("12월 5일부터 2월 28일까지\n\n월요일은 쉽니다\n입장은 마감 한 시간 전까지", "December 5 to February 28\n\nClosed on Mondays\nLast entry one hour before closing");
                var words = new Ocr.OcrOutput(Tr("빛의 온도", "The warmth of light") + "\n" + dates.Split('\n')[0], [], "ko");
                var text = host.TextCard(words, true);
                SaveFloatSheet(path + "notices.png",
                    new StackPanel
                    {
                        Children = { NoticeWindow.Sheet(start), NoticeWindow.Sheet(SampleDone("Codex", Tr("결제 모듈 테스트 추가", "Add payment module tests"), 12)),
                        NoticeWindow.Sheet(SampleLimit("Claude Ultra", Tr("주간", "Weekly"), 18, new TimeSpan(2, 4, 0, 0))), NoticeWindow.Sheet(SampleRecover("ChatGPT Plus", Tr("5시간", "5-hour"))) }
                    },
                    new StackPanel { Children = { NoticeWindow.Sheet(host.CopiedCard(shot, poster, Path.Combine(Paths.Screenshots, "Bloom.png"))), NoticeWindow.Sheet(text) } });
                Notices.Own(text);
                text.Buttons![2].Run();
                host.NothingRead(false);
                await Task.Delay(400);
                Notices.CaptureForQa(path + "lens.png");
                Application.Current.Windows.OfType<NoticeWindow>().Single().Clear();

                var placer = NoticePlacer.ForQa(new Rect(0, 0, 800, 540), new Rect(290, 0, 220, 35), Theme.P.TileOn);
                placer.Left = placer.Top = -32000;
                placer.Show();
                placer.DragTo(new Point(225, 10), false);
                placer.UpdateLayout();
                placer.Capture(path + "place.png");
                placer.Close();
            }
        }
        finally
        {
            settings.Close();
            (s.UiStyle, s.Theme, s.NoticeSize, s.Notices, Notices.Quiet, Launch.SetClipboard) = was;
            SettingEffects.UiStyle(s.UiStyle);
        }
    }
}
