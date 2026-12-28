using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Music;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set states`: every shared control in every state it has (at rest, under the pointer, pressed, with the
/// keyboard), one sheet for each style and theme, then the small windows that ask for a value, the alarm's card and a
/// tooltip. The pointer and the presses are events raised on the control alone, in a window off the screen that is not
/// activated as it opens.
internal static partial class Captures
{
    private enum PartState { Rest, Over, Down, Keys }

    /// A control of the sheet. `Under`: what of it the pointer is over, the whole of it without one. `Keys`: how the
    /// keyboard's look is put on it, where it is neither a field nor a Tab stop.
    private sealed record StatePart(string Name, Func<FrameworkElement> Make, PartState[] States, Func<FrameworkElement, UIElement>? Under = null, Action<FrameworkElement>? Keys = null);

    private const double StateScale = 1.5, StateLabel = 130, StatePad = 16, StageWidth = 520, StageHeight = 260;

    private static async Task StateScreens(Host host, Launcher w, string dir)
    {
        var s = Settings.Current;
        string wasStyle = s.UiStyle, wasTheme = s.Theme;
        try
        {
            foreach (var (style, theme) in DrawnLooks)
            {
                s.UiStyle = style;
                UiStyle.RaiseChanged();
                Theme.Apply(theme);
                string p = Path.Combine(dir, $"{Code}-{style}-{theme}");
                await StateSheet(p + "-1-states.png");
                SaveConfirm(ValueWindow.WrongForQa(Tr("JRiver 주소", "JRiver URL"),
                    Tr($"JRiver가 실행되는 PC의 주소입니다 (기본 {Mcws.DefaultAddress}). JRiver의 Media Network를 켜야 웹 서비스(MCWS)가 열립니다.", $"Address of the PC running JRiver (default: {Mcws.DefaultAddress}). Enable Media Network in JRiver to turn on the web service (MCWS)."),
                    "musik", Tr("http://주소:포트 형식으로 적으세요", "Enter in http://host:port format")), p + "-2-value.png");
                SaveConfirm(ApiKeyWindow.ForQa(ApiProviders.All[0]), p + "-3-key.png");
                var alarm = new AlarmWindow(new TimerEntry { Kind = "reminder", Label = Tr("빨래 확인", "Check the laundry"), Due = DateTimeOffset.Now.ToUnixTimeMilliseconds() }, _ => { }, false);
                var card = (FrameworkElement)alarm.Content;
                alarm.Content = null;
                SaveLoose(card, p + "-4-alarm.png");
                var notices = new NoticeWindow { Offscreen = true };
                notices.Add(SampleWaiting("Claude Code", Tr("빌드 스크립트 정리", "Tidy the build script"), "a") with
                {
                    Body = "npm run build",
                    Buttons = [(Tr("허용", "Allow"), () => { }), (Tr("항상 허용", "Always Allow"), () => { }), (Tr("거절", "Deny"), () => { })],
                });
                notices.Add(SampleDone("Codex", Tr("결제 모듈 테스트 추가", "Add payment module tests"), 12) with { ActionText = Tr("AI 채팅 열기", "Open AI Chat"), Action = () => { } });
                await Task.Delay(700); // the cards come in
                await notices.Dispatcher.InvokeAsync(() => notices.Capture(p + "-6-notice.png"), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                notices.Close();
            }
        }
        finally
        {
            s.UiStyle = wasStyle;
            UiStyle.RaiseChanged();
            Theme.Apply(wasTheme);
        }
    }

    private static StatePart[] StateParts()
    {
        PartState[] all = [PartState.Rest, PartState.Over, PartState.Down, PartState.Keys], pointed = [PartState.Rest, PartState.Over, PartState.Down],
            typed = [PartState.Rest, PartState.Keys];
        static FrameworkElement Stop(SmoothBorder b)
        {
            TutorialParts.TabStop(b, Radii.Grown(b.CornerRadius, 2));
            return b;
        }
        (string, string)[] days = [("day", Tr("오늘", "Today")), ("week", Tr("이번 주", "This week")), ("month", Tr("오늘까지 30일", "Last 30 days"))];
        FrameworkElement Tile(TileMark mark, bool on) => new PictureTile(TutorialArt.For(TutorialScene.HomeFiles, 132, 46), 60, Tr("파일 검색", "Search Files"), Tr("이름으로 찾기", "Find by name"), mark, on) { Width = 172 };
        FrameworkElement Line(bool on) => ThumbRow.Switched(TutorialArt.For(TutorialScene.ThumbGlass, 64, 38), Tr("유리 효과", "Glass Effect"), Tr("창 뒤가 살짝 비칩니다", "Slightly shows what's behind the window"), on, _ => { });
        return
        [
            new("ActionButton main", () => Stop(ActionButton.Make(Tr("저장", "Save"), true, () => { })), all),
            new("ActionButton", () => Stop(ActionButton.Make(Tr("취소", "Cancel"), false, () => { })), all),
            new("ActionButton danger", () => ActionButton.Make(Tr("지우기", "Clear"), ButtonTone.Danger, () => { }), pointed),
            new("Primary", () => ActionButton.Primary(Tr("열기", "Open"), "Enter", () => { }), pointed),
            new("Quiet", () => ActionButton.Quiet(Tr("복사", "Copy"), "Ctrl+C", () => { }), pointed),
            new("TextButton", () => ToolUi.TextButton(Tr("키 발급 페이지 열기", "Open Key Page"), () => { }), pointed),
            new("Button", () => ToolUi.Button(G.Copy, "", () => { }), pointed),
            new("Switch off", () => new Switch(false), pointed),
            new("Switch on", () => new Switch(true), pointed),
            new("Segmented", () => new Segmented(days, "week"), all, el => Pointed(el, 0), el =>
            {
                ((Segmented)el).TakeKeyboard();
                TutorialParts.RingForQa(Pointed(el, 1));
            }),
            new("Dropdown", () => new Dropdown(days.Select(d => (d.Item1, d.Item2, (string?)null)).ToArray(), "week"), pointed),
            new("KeyRecorder", () => new KeyRecorder("ctrl+alt+v"), all, Keys: el => ((KeyRecorder)el).Start()),
            new("TextField", () => new TextField(Tr("파일 검색", "Search Files"), Tr("이름", "Name")), typed),
            new("ColourField", () => new ColourField("#7EA8C4"), typed),
            new("DurationField", () => new DurationField(90, 6000, DurationField.MinutesHours), typed),
            new("Swatches", () => new Swatches(Accents.Dots(null, Theme.P.Dark), Accents.All[2].Key, Accents.CustomKey, onLine: true), [PartState.Rest, PartState.Over], el => Pointed(el, 0)),
            new("LevelSlider", () => new LevelSlider(60, 0, 100, v => v + "%"), pointed, el => Seen<WideSlider>(el).First()),
            new("Tile picked", () => Tile(TileMark.Pick, true), [PartState.Rest, PartState.Over, PartState.Keys]),
            new("Tile to pick", () => Tile(TileMark.Pick, false), pointed),
            new("Tile switched on", () => Tile(TileMark.Badge, true), pointed),
            new("Tile switched off", () => Tile(TileMark.Badge, false), pointed),
            new("Row", () => Line(true), [PartState.Rest, PartState.Over, PartState.Keys]),
        ];
    }

    /// Everything of a kind under `el`, itself among them.
    private static IEnumerable<T> Seen<T>(DependencyObject el) where T : DependencyObject
    {
        if (el is T t) yield return t;
        for (int i = 0, n = VisualTreeHelper.GetChildrenCount(el); i < n; i++)
            foreach (var under in Seen<T>(VisualTreeHelper.GetChild(el, i))) yield return under;
    }

    /// The option of a choice the pointer is over: the `at`th that takes a click.
    private static SmoothBorder Pointed(FrameworkElement el, int at) => Seen<SmoothBorder>(el).Where(b => b.Cursor == Cursors.Hand && b != el).ElementAt(at);

    private static async Task StateSheet(string file)
    {
        var place = new Grid();
        var deck = new AdornerDecorator { Child = place };
        var stage = new Window
        {
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -32000,
            Top = -32000,
            Width = StageWidth,
            Height = StageHeight,
            Background = Theme.P.Solid,
            Content = deck,
            UseLayoutRounding = true,
        };
        TextOptions.SetTextFormattingMode(stage, TextFormattingMode.Display);
        stage.Show();
        var rows = new List<(string Name, List<BitmapSource> Cells)>();
        foreach (var part in StateParts())
        {
            var cells = new List<BitmapSource>();
            foreach (var state in part.States) cells.Add(await StateCell(deck, place, part, state));
            rows.Add((part.Name, cells));
        }
        stage.Close();
        double wide = rows.Max(r => r.Cells.Sum(c => c.Width)) + StateLabel + 2 * StatePad, high = rows.Sum(r => r.Cells.Max(c => c.Height)) + 2 * StatePad;
        var sheet = new DrawingVisual();
        using (var dc = sheet.RenderOpen())
        {
            dc.DrawRectangle(Theme.P.Solid, null, new Rect(0, 0, wide, high));
            dc.DrawRoundedRectangle(Theme.P.Card, null, new Rect(StateLabel, StatePad / 2, wide - StateLabel - StatePad / 2, high - StatePad), StatePad, StatePad);
            double y = StatePad;
            foreach (var (name, cells) in rows)
            {
                double row = cells.Max(c => c.Height), x = StateLabel + StatePad;
                var label = new FormattedText(name, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Theme.Sans, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 11.5, Theme.P.TextDim, StateScale);
                dc.DrawText(label, new Point(StatePad, y + (row - label.Height) / 2));
                foreach (var cell in cells)
                {
                    dc.DrawImage(cell, new Rect(x, y + (row - cell.Height) / 2, cell.Width, cell.Height));
                    x += cell.Width;
                }
                y += row;
            }
        }
        SaveVisual(sheet, new Size(wide, high), file);
    }

    /// `part` made anew and put in `state`, drawn with the room its ring needs round it.
    private static async Task<BitmapSource> StateCell(AdornerDecorator deck, Grid place, StatePart part, PartState state)
    {
        const double round = 10;
        var el = part.Make();
        el.HorizontalAlignment = HorizontalAlignment.Left;
        el.VerticalAlignment = VerticalAlignment.Top;
        el.Margin = new Thickness(round);
        place.Children.Clear();
        place.Children.Add(el);
        deck.UpdateLayout();
        var under = part.Under?.Invoke(el) ?? el;
        void Raise(RoutedEvent of) => under.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = of });
        if (state is PartState.Over or PartState.Down) Raise(Mouse.MouseEnterEvent);
        if (state is PartState.Down) under.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent });
        if (state is PartState.Keys) (part.Keys ?? TutorialParts.RingForQa)(el);
        await Task.Delay(state is PartState.Rest ? 30 : 160); // a switch and a slider may move to the state
        deck.UpdateLayout();
        var size = new Size(el.ActualWidth + 2 * round, el.ActualHeight + 2 * round);
        var drawn = new RenderTargetBitmap((int)Math.Ceiling(size.Width * StateScale), (int)Math.Ceiling(size.Height * StateScale), 96 * StateScale, 96 * StateScale, PixelFormats.Pbgra32);
        drawn.Render(deck);
        drawn.Freeze();
        return drawn;
    }

    /// Something that is no window's content, on the page's plain colour with room round it.
    private static void SaveLoose(FrameworkElement el, string file)
    {
        var ground = new Border { Background = Theme.P.Solid, Child = el, Padding = new Thickness(StatePad) };
        ground.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        ground.Arrange(new Rect(ground.DesiredSize));
        ground.UpdateLayout();
        SaveVisual(ground, ground.RenderSize, file);
    }

    private static void SaveVisual(Visual drawn, Size size, string file)
    {
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(size.Width * StateScale), (int)Math.Ceiling(size.Height * StateScale), 96 * StateScale, 96 * StateScale, PixelFormats.Pbgra32);
        bitmap.Render(drawn);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(file);
        png.Save(stream);
    }
}
