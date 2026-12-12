using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Board.OpenUi;
using Bloom.Core;
using Bloom.Ui;
using Bloom.Ui.Board;

namespace Bloom.App;

/// The tables and charts of live cards (board-ui-data-*.png), part of `--qa-set board-ui`: each scene is a few cards drawn
/// off the screen from fixed OpenUI Lang programs, the data parts built by LiveCardControls as a live card builds them,
/// in the dark theme and in the light theme with the sky accent (so the series colours start from sky). Scene 1 is the
/// approved look (a stacked bar and a table, a grouped bar and a line, a ranking and a donut), scene 2 the four added
/// charts and a paged table, scene 3 the narrow cards (200 wide). Read back into board-ui.txt: the height each part took,
/// the names a screen reader gets, the tooltip over a mark, the page the table turned to.
internal static partial class Captures
{
    private const double DataCardWidth = 284, DataCardNarrow = 200, DataCardPad = 12, DataHeader = 24, DataGap = 10, DataScale = 2;

    private static async Task BoardUiDataScreens(string dir, StringBuilder log)
    {
        var settings = Settings.Current;
        (string? accent, string? customAccent, string theme) = (settings.Accent, settings.AccentCustom, settings.Theme);
        try
        {
            foreach (var (look, themeName, accentKey) in new[] { ("dark", "dark", "rose"), ("light", "light", "sky") })
            {
                settings.Accent = accentKey;
                Theme.Apply(themeName);
                var sets = new[]
                {
                    DataScene(1, [(Tr("촬영 예산", "Shoot budget"), DataCardWidth, BudgetProgram()), (Tr("주별 진행", "Weekly progress"), DataCardWidth, WeeksProgram()), (Tr("채널 반응", "Channel reach"), DataCardWidth, ChannelsProgram())]),
                    DataScene(2, [(Tr("채널별 방문", "Visits by channel"), DataCardWidth, AreaScatterProgram()), (Tr("시안 비교", "Option comparison"), DataCardWidth, RadarRadialProgram()), (Tr("촬영 일정", "Shoot schedule"), DataCardWidth, ScheduleProgram())]),
                    DataScene(3, [(Tr("방문", "Visits"), DataCardNarrow, NarrowProgram("area")), (Tr("비교", "Compare"), DataCardNarrow, NarrowProgram("radar")), (Tr("달성", "Goals"), DataCardNarrow, NarrowProgram("radial")), (Tr("반응", "Reach"), DataCardNarrow, NarrowProgram("scatter"))]),
                };
                foreach (var scene in sets)
                {
                    string file = $"board-ui-data-{scene.Number}-{look}.png";
                    SavePng(scene.Picture, Path.Combine(dir, file));
                    log.AppendLine($"data {file}: {scene.Report}");
                }
                if (look == "dark") await DataInteractions(dir, log);
            }
        }
        catch (Exception e)
        {
            log.AppendLine("data scenes error: " + e);
        }
        finally
        {
            (settings.Accent, settings.AccentCustom) = (accent, customAccent);
            Theme.Apply(theme);
        }
    }

    /// The tooltip over a bar, the pager's second page, and what a screen reader says, in the dark theme.
    private static async Task DataInteractions(string dir, StringBuilder log)
    {
        var (root, parts, errors) = DataCards([(Tr("촬영 일정", "Shoot schedule"), DataCardWidth, ScheduleProgram()), (Tr("주별 진행", "Weekly progress"), DataCardWidth, WeeksProgram())]);
        log.AppendLine("data interaction cards: " + errors);
        var table = parts.OfType<LiveCardTable>().First();
        var bar = parts.OfType<LiveCardChart>().First(c => c.Kind == "BarChart");
        string hit = bar.TooltipAt(new Point(bar.ActualWidth / 2, bar.ActualHeight / 2)) ?? "none";
        log.AppendLine($"data tooltip at the middle of the bar chart: {Q(hit)}, at its corner: {Q(bar.TooltipAt(new Point(1, 1)) ?? "none")}");
        log.AppendLine("data screen reader: " + string.Join(" | ", parts.Select(p => UIElementAutomationPeer.CreatePeerForElement(p)!.GetName())));

        var next = AllIn<InvokeBorder>(table).FirstOrDefault(b => AutomationProperties.GetName(b) == Tr("다음", "Next"));
        log.AppendLine($"data pager before: {DataPagerLabel(table)}, next drawn {next is not null}");
        if (next is not null)
        {
            ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(next).GetPattern(PatternInterface.Invoke)!).Invoke();
            await Task.Delay(200);
            root.Measure(new Size(root.DesiredSize.Width, double.PositiveInfinity));
            log.AppendLine($"data pager after next: {DataPagerLabel(table)}, height {table.DesiredSize.Height:0}");
            SavePng((BitmapSource)BoardUiLayer.Snapshot(root, root.DesiredSize, DataScale), Path.Combine(dir, "board-ui-data-4-page2.png"));
        }
    }

    private static string DataPagerLabel(LiveCardTable table) => AllIn<TextBlock>(table).FirstOrDefault(t => t.Text.Contains(" / ", StringComparison.Ordinal))?.Text ?? "none";

    /// A picture of the cards side by side and a line on what they hold.
    private sealed record DataSceneResult(int Number, BitmapSource Picture, string Report);

    private static DataSceneResult DataScene(int number, (string Title, double Width, string Program)[] cards)
    {
        var (root, parts, errors) = DataCards(cards);
        var size = root.DesiredSize;
        var picture = (BitmapSource)BoardUiLayer.Snapshot(root, size, DataScale);
        string heights = string.Join(", ", parts.Select(p => $"{LiveCardControls.PartName(p is LiveCardChart c ? c.Kind : "Table")} {p.DesiredSize.Width:0}x{p.DesiredSize.Height:0}"));
        return new DataSceneResult(number, picture, $"{size.Width:0}x{size.Height:0}, {heights}, {errors}");
    }

    /// The cards in a row on the board's ground, measured; the data parts they hold in order.
    private static (Border Root, List<FrameworkElement> Parts, string Errors) DataCards((string Title, double Width, string Program)[] cards)
    {
        var colors = BoardCanvasColors.FromTheme();
        var kit = new LiveCardKit();
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var parts = new List<FrameworkElement>();
        var errors = new List<string>();
        foreach (var (title, width, program) in cards)
        {
            var session = OpenUiSession.Open(BloomBoardLibrary.Library, program, null, BloomBoardLibrary.Functions);
            errors.AddRange(session.Errors.Select(e => $"{title}: {e.Code} {e.Message}"));
            var controls = new LiveCardControls(new LiveCardView(kit), kit, preview: false);
            var body = new StackPanel();
            foreach (var node in DataNodes(session.Root))
            {
                var part = controls.Build(node);
                part.Margin = new Thickness(0, body.Children.Count == 0 ? 0 : DataGap, 0, 0);
                body.Children.Add(part);
                parts.Add(part);
            }
            var head = new Border
            {
                Height = DataHeader,
                Background = new SolidColorBrush(colors.CardHeaderBg),
                Child = new TextBlock { Text = title, FontSize = 10, Foreground = Theme.P.TextDim, FontFamily = Theme.Sans, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 9, 0) },
            };
            var card = new Border
            {
                Width = width,
                Margin = new Thickness(0, 0, 16, 0),
                Background = new SolidColorBrush(colors.CardBg),
                BorderBrush = new SolidColorBrush(colors.CardBorder),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                VerticalAlignment = VerticalAlignment.Top,
                ClipToBounds = true,
                Child = new StackPanel { Children = { head, new Border { Padding = new Thickness(DataCardPad, 11, DataCardPad, DataCardPad), Child = body } } },
            };
            row.Children.Add(card);
        }
        var root = new Border { Background = new SolidColorBrush(colors.Ground), Padding = new Thickness(20, 20, 4, 20), Child = row };
        root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        root.Arrange(new Rect(root.DesiredSize));
        root.UpdateLayout();
        return (root, parts, errors.Count == 0 ? "no program errors" : string.Join("; ", errors));
    }

    /// The Table and chart nodes of a tree, in order.
    private static IEnumerable<OpenUiNode> DataNodes(OpenUiNode? node)
    {
        if (node is null) yield break;
        if (LiveCardControls.DataParts.Contains(node.Type))
        {
            yield return node;
            yield break;
        }
        foreach (var child in node.Children())
            foreach (var found in DataNodes(child)) yield return found;
    }

    private static string DataList(params string[] items) => "[" + string.Join(", ", items.Select(Q)) + "]";

    /// A stacked bar and a table.
    private static string BudgetProgram()
    {
        string items = DataList(Tr("스튜디오", "Studio"), Tr("모델", "Model"), Tr("소품", "Props"), Tr("보정", "Retouching"), Tr("식비", "Meals"));
        string states = DataList(Tr("확정", "Confirmed"), Tr("확정", "Confirmed"), Tr("견적 중", "Pending quote"), Tr("확정", "Confirmed"), Tr("예상", "Estimated"));
        var (item, amount, state) = BudgetHeads();
        return $"""
            root = Stack([split, budget])
            split = SingleStackedBarChart({items}, [120, 90, 45, 60, 25])
            budget = Table([Col({Q(item)}, {items}), Col({Q(amount)}, [120, 90, 45, 60, 25], "number"), Col({Q(state)}, {states})])
            """;
    }

    /// The budget table's column heads, outside the programs' text so tools\lang.py finds their Tr calls.
    private static (string Item, string Amount, string State) BudgetHeads() =>
        (Tr("항목", "Item"), Tr("금액(만 원)", "Amount"), Tr("상태", "State"));

    /// A grouped bar with a missing value, and a line with two series.
    private static string WeeksProgram()
    {
        string weeks = DataList(Tr("1주", "W1"), Tr("2주", "W2"), Tr("3주", "W3"), Tr("4주", "W4"));
        string days = DataList(Tr("월", "Mon"), Tr("화", "Tue"), Tr("수", "Wed"), Tr("목", "Thu"), Tr("금", "Fri"), Tr("토", "Sat"), Tr("일", "Sun"));
        return $"""
            root = Stack([bars, lines])
            bars = BarChart({weeks}, [Series({Q(Tr("계획", "Plan"))}, [80, 90, 100, 70]), Series({Q(Tr("집행", "Done"))}, [75, 98, 58, null])])
            lines = LineChart({days}, [Series({Q(Tr("인스타그램", "Instagram"))}, [14, 18, 15, 22, 30, 41, 36]), Series({Q(Tr("뉴스레터", "Newsletter"))}, [8, 10, 16, 12, 14, 9, 7])], "linear", {Q(Tr("요일", "Day"))}, {Q(Tr("문의 수", "Inquiries"))})
            """;
    }

    /// A ranked horizontal bar (values written at the ends) and a donut.
    private static string ChannelsProgram()
    {
        string channels = DataList(Tr("인스타그램 릴스", "Instagram Reels"), Tr("유튜브 쇼츠", "YouTube Shorts"), Tr("뉴스레터", "Newsletter"), Tr("블로그", "Blog"));
        string devices = DataList(Tr("모바일", "Mobile"), Tr("데스크톱", "Desktop"), Tr("태블릿", "Tablet"));
        return $"""
            root = Stack([ranking, donut])
            ranking = HorizontalBarChart({channels}, [Series({Q(Tr("저장 수", "Saves"))}, [412, 268, 147, 63])])
            donut = PieChart({devices}, [640, 290, 70], "donut")
            """;
    }

    /// A stacked area with axis names, and a scatter of two datasets.
    private static string AreaScatterProgram()
    {
        string weeks = DataList("1", "2", "3", "4", "5", "6");
        return $"""
            root = Stack([area, dots])
            area = AreaChart({weeks}, [Series({Q(Tr("인스타그램", "Instagram"))}, [120, 190, 260, 300, 420, 380]), Series({Q(Tr("뉴스레터", "Newsletter"))}, [60, 90, 110, 130, 150, 210])], "linear", {Q(Tr("주", "Week"))}, {Q(Tr("방문 수", "Visits"))})
            dots = ScatterChart([ScatterSeries({Q(Tr("릴스", "Reels"))}, [Point(8, 120), Point(15, 260), Point(24, 310), Point(33, 280), Point(41, 190)]), ScatterSeries({Q(Tr("쇼츠", "Shorts"))}, [Point(12, 150), Point(22, 160), Point(30, 220), Point(47, 130), Point(52, 100)])], {Q(Tr("길이(초)", "Length (s)"))}, {Q(Tr("저장 수", "Saves"))})
            """;
    }

    /// A radar of two series and a radial chart of four goals.
    private static string RadarRadialProgram()
    {
        string measures = DataList(Tr("가독성", "Readability"), Tr("개성", "Character"), Tr("가격", "Price"), Tr("일관성", "Consistency"), Tr("여백", "Spacing"));
        string goals = DataList(Tr("인스타그램", "Instagram"), Tr("유튜브", "YouTube"), Tr("뉴스레터", "Newsletter"), Tr("블로그", "Blog"));
        return $"""
            root = Stack([radar, goals])
            radar = RadarChart({measures}, [Series({Q(Tr("시안 A", "Option A"))}, [8, 5, 6, 9, 4]), Series({Q(Tr("시안 B", "Option B"))}, [6, 9, 4, 5, 8])])
            goals = RadialChart({goals}, [92, 71, 54, 38])
            """;
    }

    /// A table of 13 rows (a pager) with a long text, and a pie of seven slices (the sixth and seventh fold into one).
    private static string ScheduleProgram()
    {
        var days = Enumerable.Range(1, 13).Select(i => Tr($"3월 {i}일", $"Mar {i}")).ToArray();
        var tasks = new[]
        {
            Tr("콘셉트 확정", "Finalize concept"), Tr("모델 미팅", "Model meeting"), Tr("소품 수선", "Prop fitting"), Tr("촬영 1일 차, 야외와 실내 세트", "Shoot day 1, outdoor and indoor sets"),
            Tr("촬영 2일 차", "Shoot day 2"), Tr("보정 맡기기", "Send for retouching"), Tr("1차 확인", "First review"), Tr("수정 요청", "Change requests"), Tr("2차 확인", "Second review"),
            Tr("납품 준비", "Prepare delivery"), Tr("납품", "Delivery"), Tr("정산", "Settlement"), Tr("회고", "Debrief"),
        };
        string states = DataList([.. Enumerable.Range(0, 13).Select(i => i < 3 ? Tr("완료", "Done") : Tr("예정", "Planned"))]);
        string parts = DataList(Tr("스튜디오", "Studio"), Tr("모델", "Model"), Tr("소품", "Props"), Tr("보정", "Retouching"), Tr("식비", "Meals"), Tr("교통", "Travel"), Tr("기타 비용", "Misc"));
        return $"""
            root = Stack([plan, share])
            plan = Table([Col({Q(Tr("날짜", "Date"))}, {DataList(days)}), Col({Q(Tr("할 일", "Task"))}, {DataList(tasks)}), Col({Q(Tr("상태", "State"))}, {states})])
            share = PieChart({parts}, [120, 90, 45, 60, 25, 20, 10])
            """;
    }

    /// One of the four added charts on its own, for a narrow card.
    private static string NarrowProgram(string chart)
    {
        string weeks = DataList("1", "2", "3", "4", "5", "6");
        string measures = DataList(Tr("가독성", "Readability"), Tr("개성", "Character"), Tr("일관성", "Consistency"), Tr("여백", "Spacing"));
        string goals = DataList(Tr("인스타그램", "Instagram"), Tr("유튜브", "YouTube"), Tr("뉴스레터", "Newsletter"));
        return chart switch
        {
            "area" => $"root = Stack([c])\nc = AreaChart({weeks}, [Series({Q(Tr("릴스", "Reels"))}, [120, 190, 260, 300, 420, 380]), Series({Q(Tr("쇼츠", "Shorts"))}, [60, 90, 110, 130, 150, 210])])",
            "radar" => $"root = Stack([c])\nc = RadarChart({measures}, [Series({Q(Tr("시안 A", "Option A"))}, [8, 5, 9, 4]), Series({Q(Tr("시안 B", "Option B"))}, [6, 9, 5, 8])])",
            "radial" => $"root = Stack([c])\nc = RadialChart({goals}, [92, 71, 54])",
            _ => $"root = Stack([c])\nc = ScatterChart([ScatterSeries({Q(Tr("릴스", "Reels"))}, [Point(8, 120), Point(24, 310), Point(41, 190)]), ScatterSeries({Q(Tr("쇼츠", "Shorts"))}, [Point(12, 150), Point(30, 220), Point(52, 100)])])",
        };
    }
}
