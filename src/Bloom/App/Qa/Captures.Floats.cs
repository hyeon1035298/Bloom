using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Core;
using Bloom.Music;
using Bloom.Ocr;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// --demo --qa-set floats: the floating controls at rest. Only the detached contents are drawn:
/// no recorder, screen grab, audio file, media session or press.
internal static partial class Captures
{
    private static Task FloatScreens(Host host, Launcher w, string dir)
    {
        if (!Demo.On) throw new InvalidOperationException("The floats set needs --demo.");
        var settings = Settings.Current;
        var was = (settings.UiStyle, settings.PlayerMode);
        var queue = MusicPlayer.Queue;
        if (queue.Items.Count != 0) throw new InvalidOperationException("The floats set needs an empty queue.");
        try
        {
            settings.PlayerMode = PlayerWays.Direct;
            foreach (var name in new[] { "Low tide", "Paper lanterns", "First light" })
                queue.Add(new Track(Path.Combine(dir, name + ".wav"), name, "Studio", Album: "Sketches"));
            queue.Index = 1;
            foreach (var (style, theme) in DrawnLooks)
            {
                settings.UiStyle = style;
                UiStyle.RaiseChanged();
                Theme.Apply(theme);
                string path = Path.Combine(dir, $"{Lang.Code}-{style}-{theme}");
                FloatSheet(host, path + "-floats.png");
                MenuSheet(path + "-menus.png");
                AppSongSheet(path + "-player.png");
            }
        }
        finally
        {
            queue.Clear();
            (settings.UiStyle, settings.PlayerMode) = was;
            UiStyle.RaiseChanged();
            Theme.Apply(settings.Theme);
        }
        return Task.CompletedTask;
    }

    private static void FloatSheet(Host host, string file)
    {
        var area = new ScreenRect(0, 0, 1920, 1080);
        var island = new Palette();
        island.Apply(true, null);
        var bars = new StackPanel();
        foreach (var kind in new[] { RecordSurfaceKind.Plain, RecordSurfaceKind.Pill, RecordSurfaceKind.Island })
        {
            var surface = new RecordSurface(kind, new Rect(0, 0, 360, 32));
            var pair = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (bool recording in new[] { false, true })
            {
                var bar = new RecordBar(surface, area, kind == RecordSurfaceKind.Island ? island : Theme.P, true, kind != RecordSurfaceKind.Pill);
                pair.Children.Add(new Border { Padding = new Thickness(16), Child = bar.Sample(recording) });
                bar.Close();
            }
            bars.Children.Add(pair);
        }
        var countdown = new RecordCountdown(area);
        var disc = (FrameworkElement)countdown.Content;
        countdown.Content = null;
        countdown.Close();

        const int width = 264, height = 158;
        var art = new DrawingVisual();
        using (var dc = art.RenderOpen()) DeskPoster(dc, new Rect(0, 0, width, height));
        var poster = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        poster.Render(art);
        var pixels = new byte[width * height * 4];
        poster.CopyPixels(pixels, width * 4, 0);
        var pin = new PinWindow(host, new LensShot(new ScreenRect(0, 0, width, height), pixels, "", DateTime.Now));
        var pinned = pin.Sample();
        (pinned.Width, pinned.Height) = (width, height);
        var player = new PlayerTool();
        try
        {
            player.PositionForQa(TimeSpan.FromSeconds(84), TimeSpan.FromSeconds(210));
            var frame = PlayerSheet(player, player.Opens);
            var toast = new ToastCard();
            toast.Hold(Tr("복사 완료", "Copied"));
            var bottom = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(16) };
            bottom.Children.Add(pinned);
            bottom.Children.Add(new Border { Padding = new Thickness(32), Child = disc });
            bottom.Children.Add(new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    TipPicture(Tr("도구 붙이기 (Ctrl+J)", "Dock Tool (Ctrl+J)")),
                    toast,
                },
            });
            bars.Children.Add(bottom);
            SaveFloatSheet(file, bars, frame);
        }
        finally
        {
            player.Closed();
            pin.Close();
        }
    }

    /// The mini player's window as its tool draws it, so large.
    private static FrameworkElement PlayerSheet(PlayerTool player, Size size)
    {
        player.WindowButtons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children =
            {
                ToolHead.Key(ToolHead.Dock, Tr("런처에 붙이기", "Attach to launcher"), () => { }),
                ToolHead.TopKey(() => { }, out _),
                ToolHead.Key(G.Close, Tr("닫기", "Close"), () => { }),
            },
        };
        (player.View.Width, player.View.Height) = (size.Width, size.Height);
        return player.View;
    }

    /// The mini player with another app's song: that app without a window, with one, and the pointer on its name then.
    private static void AppSongSheet(string file)
    {
        OtherApps.SetForQa(new MediaNow("Spotify.exe", Tr("새벽 산책", "Morning Walk"), Tr("데모 테이프", "Demo Tape"), MediaStatus.Paused,
            TimeSpan.FromSeconds(74), TimeSpan.FromSeconds(212), true, true, true, false)
        { CanSeek = true, CanShuffle = true, Shuffle = true, CanRepeat = true, Repeat = Repeat.All });
        var window = new OpenWindow { Handle = 1, Title = "Spotify", Exe = @"C:\Apps\Spotify.exe", App = "Spotify", Match = new MatchTarget("Spotify") };
        var players = new List<PlayerTool>();
        try
        {
            var frames = new List<FrameworkElement>();
            foreach (var (open, over) in new[] { (false, false), (true, false), (true, true) })
            {
                OpenWindows.SetForQa(open ? [window] : []);
                var player = new PlayerTool();
                players.Add(player);
                if (over) player.PointAtAppForQa();
                frames.Add(PlayerSheet(player, player.Opens));
            }
            SaveFloatSheet(file, [.. frames]);
        }
        finally
        {
            foreach (var player in players) player.Closed();
            OtherApps.Forget();
            OpenWindows.SetForQa(null);
        }
    }

    /// A ToolTip can only have a Popup for a parent. Draw it on its own, then put its picture on the sheet.
    private static Image TipPicture(string text)
    {
        var tip = new ToolTip { Content = text };
        tip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        LayOut(tip, tip.DesiredSize);
        var image = new RenderTargetBitmap((int)Math.Ceiling(tip.ActualWidth), (int)Math.Ceiling(tip.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        image.Render(tip);
        return new Image { Source = image, Stretch = Stretch.None, Margin = new Thickness(0, 0, 0, 12) };
    }

    private static void MenuSheet(string file)
    {
        var dropdown = new Dropdown([
            ("day", Tr("오늘", "Today"), null), ("week", Tr("이번 주", "This week"), null),
            ("month", Tr("오늘까지 30일", "Last 30 days"), Tr("기본", "Default")),
        ], "week");
        var menu = new PopupMenu().Sample([
            new() { Title = Tr("열기", "Open"), Glyph = G.App },
            new() { Title = Tr("폴더에서 보기", "Show in folder"), Glyph = G.Folder },
            new() { Title = "" },
            new() { Title = Tr("검색에서 숨기기", "Hide from search"), Glyph = G.Hide, Danger = true },
        ], 1);
        var picker = new PickerMenu(264).Sample([
            PickerItem.Section(Tr("AI 계정", "AI Accounts")),
            new("Studio", "Claude", () => PickerMenu.Mark("claude", "Claude"), () => PickerMenu.Number("64%"), true),
            new("Work", "ChatGPT", () => PickerMenu.Mark("chatgpt", "ChatGPT"), () => PickerMenu.Number("38%")),
        ]);
        var languages = new LanguageMenu().Sample(Tr("인식 언어", "Recognition language"), "ja", Tr("PC 언어", "PC language"), "");
        var pane = new MdPane(MarkdownNote + MarkdownNote, false, null, false, true) { Width = 300, Height = 196 };
        var steps = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { PickerButtons.Cancel(() => { }), PickerButtons.Apply(Tr("적용", "Apply"), "Enter", () => { }) },
        };
        var keys = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 8, 0, 8),
            Children =
            {
                new ToggleKey(Tr("마이크", "Microphone"), true),
                HeadChip.Make(Tr("복사", "Copy"), () => { }, accent: true),
                TutorialParts.Link(Tr("열기", "Open"), () => { }),
            },
        };
        foreach (FrameworkElement key in keys.Children) key.Margin = new Thickness(0, 0, 8, 0);
        var left = new StackPanel { Children = { dropdown.Choices(), menu } };
        var line = ActionButton.Line(ActionButton.Step(Tr("저장", "Save"), () => { }),
            ActionButton.Step(Tr("지우기", "Clear"), () => { }, ButtonTone.Danger),
            ActionButton.Quiet(Tr("취소", "Cancel"), null, () => { }));
        var right = new StackPanel { Children = { picker, steps, pane, keys, line } };
        SaveFloatSheet(file, left, languages, right);
    }

    private static void SaveFloatSheet(string file, params FrameworkElement[] parts)
    {
        var sheet = new StackPanel { Orientation = Orientation.Horizontal, Background = Theme.P.Solid, UseLayoutRounding = true };
        TextOptions.SetTextFormattingMode(sheet, TextFormattingMode.Display);
        foreach (var part in parts) sheet.Children.Add(new Border { Padding = new Thickness(16), VerticalAlignment = VerticalAlignment.Top, Child = part });
        sheet.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        LayOut(sheet, sheet.DesiredSize);
        Shots.Save(sheet, file);
    }
}
