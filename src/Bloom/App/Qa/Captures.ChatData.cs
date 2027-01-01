using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Ai;
using Bloom.Ui;

namespace Bloom.App;

/// The made-up T3 threads, answers and files `--qa-set t3chat` shows (Captures.T3Chat): a turn that runs a command, a
/// question with three answers, an approval, and an answer that made a picture and a table.
internal static partial class Captures
{
    private static readonly List<T3Project> ChatProjects =
    [
        new("p1", "shop-web", @"C:\work\shop-web", "claudeAgent", "claude-opus-5-5", null),
        new("p2", "docs", @"C:\work\docs", null, null, null),
        new("p3", "infra", @"C:\work\infra", null, null, null),
    ];

    private static List<T3Row> ChatRows()
    {
        DateTime now = DateTime.UtcNow;
        T3Row Row(string id, string? projectId, string ko, string en, string status, string model, double minutesAgo, bool settled = false, int pending = 0, bool pinned = false, string instance = "claudeAgent") =>
            new(id, projectId, Tr(ko, en), status, instance, model, now.AddMinutes(-minutesAgo), settled, pending, pinned);
        var rows = new List<T3Row>
        {
            Row("qa-a1", "p1", "결제 화면 테스트 보강", "Shore up the checkout tests", "running", "claude-opus-5-5", 1),
            Row("qa-a2", "p1", "로그인 범위 정하기", "Scope the login rework", "waiting", "claude-opus-5-5", 6, pending: 1),
            Row("qa-a3", "p1", "의존성 올리기", "Bump the dependencies", "idle", "claude-sonnet-5-5", 95, pinned: true),
            Row("qa-b1", "p2", "README 번역 점검", "Check the README translation", "idle", "gpt-6", 25 * 60, instance: "codex"),
            Row("qa-b2", "p2", "변경 기록 정리", "Tidy the changelog", "completed", "claude-sonnet-5-5", 26 * 60, settled: true),
            Row("qa-c1", "p3", "배포 설정 바꾸기", "Change the deploy settings", "waiting", "gpt-6", 30, pending: 1, instance: "codex"),
            Row("qa-s1", null, "정규식 하나 짜기", "Write one regex", "idle", "claude-haiku-5-5", 3 * 24 * 60),
        };
        for (int i = 0; i < 6; i++) rows.Insert(5 + i, Row("qa-c" + (2 + i), "p3", "작은 수정 " + (i + 1), "Small fix " + (i + 1), "idle", "claude-sonnet-5-5", 200 + 60 * i));
        return rows;
    }

    private static T3Item ChatItem(int position, string type, string status, string ko, string en, string? title = null) => new(position, "qa-item-" + position, type, status, Tr(ko, en), title, false);

    /// A turn at work: files read and commands run before, the files its last run changed, and a command that has run for
    /// a little over a minute.
    private static List<T3Item> ChatRunning()
    {
        var items = new List<T3Item>
        {
            ChatItem(0, "user_message", "completed", "결제 화면 테스트가 얇아. 쿠폰이랑 카드 실패도 넣고 전부 통과시켜줘", "The checkout tests are thin. Add coupons and declined cards, and get them all to pass"),
        };
        string[] read = ["checkout.test.ts", "PaymentForm.tsx", "cart.ts", "coupon.ts", "card.ts", "api.ts"];
        foreach (string file in read) items.Add(ChatItem(items.Count, "dynamic_tool", "completed", "{}", "{}", Tr(file + " 읽음", "Read " + file)));
        items.Add(ChatItem(items.Count, "command_execution", "completed", "$ git status --short", "$ git status --short"));
        items.Add(ChatItem(items.Count, "command_execution", "completed", "$ npm test -- cart\nok", "$ npm test -- cart\nok"));
        items.Add(ChatItem(items.Count, "assistant_message", "completed", "쿠폰과 카드 실패를 확인하는 테스트를 넣었어요. 지금 결제 쪽 테스트를 전부 돌려 보고 있어요.", "I added tests for coupons and declined cards, and I'm running all of the checkout tests now."));
        items.Add(ChatItem(items.Count, "checkpoint", "completed", ChatChanges, ChatChanges));
        items.Add(ChatItem(items.Count, "command_execution", "running", "$ npm test -- checkout", "$ npm test -- checkout") with { Updated = DateTime.UtcNow.AddSeconds(-72) });
        return items;
    }

    private const string ChatChanges = """
        [{"path":"src/checkout/tests/coupon.test.ts","kind":"created","additions":84,"deletions":0},
         {"path":"src/checkout/tests/card-decline.test.ts","kind":"created","additions":67,"deletions":0},
         {"path":"src/checkout/PaymentForm.tsx","kind":"modified","additions":21,"deletions":14},
         {"path":"tests/helpers/cart.ts","kind":"modified","additions":14,"deletions":9}]
        """;

    private static List<T3Item> ChatAsking() =>
    [
        ChatItem(0, "user_message", "completed", "shop-web에 로그인 붙여줘", "Add a sign-in to shop-web"),
        ChatItem(1, "assistant_message", "completed", "아직 로그인 화면이 없어요. 아래 하나만 답해 주면 바로 시작할게요.", "There is no sign-in yet. Answer this one and I'll start right away."),
    ];

    private static T3Question ChatQuestion() => new("qa-req",
    [
        new CardQuestion(Tr("어떤 로그인부터 넣을까요", "Which sign-in should come first"), Tr("범위", "Scope"),
        [
            new CardChoice(Tr("이메일", "Email"), Tr("이메일과 비밀번호로 가입", "Sign up with an address and a password")),
            new CardChoice(Tr("소셜 로그인", "Social sign-in"), Tr("쓰던 계정으로 바로 시작", "Start with an account they have")),
            new CardChoice(Tr("둘 다", "Both"), Tr("처음부터 함께 넣기", "Build them together")),
        ], false),
    ]);

    /// Two questions, one of them with several answers and long words.
    private static T3Question ChatQuestions() => new("qa-req-two",
    [
        new CardQuestion(Tr("어디까지 바꿀까요?", "How far should I go?"), Tr("범위", "Scope"),
        [
            new CardChoice(Tr("로그인 화면만 새로 만들고 세션 코드는 그대로 두기", "Only build the screen and leave the session code as it is"), Tr("가장 작은 변경입니다", "The smallest change")),
            new CardChoice(Tr("세션 처리까지", "The session handling too"), Tr("auth 폴더 전체를 나눠요", "Split up the whole auth folder")),
        ], false),
        new CardQuestion(Tr("어떤 계정으로 로그인하게 할까요?", "Which accounts should work?"), Tr("계정", "Accounts"),
        [
            new CardChoice("Google", ""), new CardChoice("Apple", ""), new CardChoice("GitHub", ""), new CardChoice(Tr("이메일", "Email"), ""),
        ], true),
    ]);

    private static List<T3Item> ChatApproving() =>
    [
        ChatItem(0, "user_message", "completed", "배포 설정에 로그인 패키지도 넣어줘", "Add the sign-in package to the deploy settings"),
        ChatItem(1, "assistant_message", "completed", "먼저 패키지를 설치해야 해요.", "The package has to be installed first."),
        ChatItem(2, "command_execution", "running", "$ npm install next-auth", "$ npm install next-auth"),
        ChatItem(3, "approval_request", "waiting", "command", "command"),
    ];

    /// A question asked with a picture, answered with a table, a picture and a file of numbers, all written in `dir`.
    private static ChatThread ChatMade(string dir)
    {
        Directory.CreateDirectory(dir);
        string asked = Path.Combine(dir, "dashboard.png"), picture = Path.Combine(dir, "errors-by-hour.png"), numbers = Path.Combine(dir, "errors-by-hour.csv");
        ChatPicture(asked, 660, 410, Color.FromRgb(0x1F, 0x33, 0x4D), Color.FromRgb(0x3A, 0x52, 0x70));
        ChatPicture(picture, 1280, 720, Color.FromRgb(0xD7, 0xE1, 0xE8), Color.FromRgb(0xE0, 0x6A, 0x3A));
        File.WriteAllText(numbers, "02,41\n03,287\n04,58\n05,22\n");
        var t = new ChatThread { Id = "qa-made", Title = Tr("로그 분석", "Log analysis"), Model = "sonnet", Updated = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() };
        t.Messages.Add(new ChatMessage { Role = "user", Text = Tr("이 시간대 에러 수를 CSV로 저장하고\n팀에 보낼 이미지도 하나 만들어 주세요", "Save the errors in these hours as a CSV\nand make a picture to send to the team"), Files = [asked] });
        t.Messages.Add(new ChatMessage
        {
            Role = "assistant",
            Text = Tr("02시부터 05시까지 408건이고 그중 **287건이 03시**에 몰려 있습니다. CSV와 이미지로 저장했습니다.\n\n| 시간 | 02시 | 03시 | 04시 | 05시 |\n| --- | --- | --- | --- | --- |\n| 에러 | 41 | **287** | 58 | 22 |\n| 비율 | 10% | **70%** | 14% | 5% |",
                "408 errors from 2 to 5 am, and **287 of them at 3**. Saved as a CSV and a picture.\n\n| Hour | 2 am | 3 am | 4 am | 5 am |\n| --- | --- | --- | --- | --- |\n| Errors | 41 | **287** | 58 | 22 |\n| Share | 10% | **70%** | 14% | 5% |"),
            Files = [numbers, picture],
        });
        return t;
    }

    /// The same without a picture: three files in a row.
    private static ChatThread ChatMadeFiles(string dir)
    {
        var files = new List<string>();
        foreach (var (name, text) in new[] { ("errors-by-hour.csv", "02,41\n03,287\n"), ("summary.md", "# Errors\n"), ("errors.json", "{}") })
        {
            files.Add(Path.Combine(dir, name));
            File.WriteAllText(files[^1], text);
        }
        var t = new ChatThread { Id = "qa-made-files", Title = Tr("에러 정리", "Error summary"), Model = "chatgpt", Updated = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() };
        t.Messages.Add(new ChatMessage { Role = "user", Text = Tr("표와 요약을 파일로 만들어 주세요", "Give me the table and a summary as files") });
        t.Messages.Add(new ChatMessage { Role = "assistant", Text = Tr("파일 세 개로 저장했습니다.", "Saved as three files."), Files = files });
        return t;
    }

    private static void ChatPicture(string file, int width, int height, Color ground, Color mark)
    {
        var drawing = new DrawingVisual();
        using (var d = drawing.RenderOpen())
        {
            d.DrawRectangle(new SolidColorBrush(ground), null, new Rect(0, 0, width, height));
            for (int i = 0; i < 8; i++)
            {
                double tall = height * (i == 3 ? 0.6 : 0.08 + 0.03 * (i % 3));
                d.DrawRectangle(new SolidColorBrush(mark) { Opacity = i == 3 ? 1 : 0.45 }, null, new Rect(width * (0.1 + 0.1 * i), height * 0.85 - tall, width * 0.06, tall));
            }
        }
        var picture = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        picture.Render(drawing);
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
        using var to = File.Create(file);
        png.Save(to);
    }
}
