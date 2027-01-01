using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The tutorial's pages that set Bloom up as they are answered: how it opens, how it looks and the home's features. Each
/// fills the page's column under its header.
internal sealed partial class OnboardingWindow
{
    // ── pieces ──────────────────────────────────────────────────────────────────────────────────
    /// The tag over a page's title in the pages shown after an update.
    private string? NewTag => UpdateOnly ? Tr("새로 추가된 안내", "Newly added") : null;

    private static T Under<T>(T e, double top) where T : FrameworkElement
    {
        e.Margin = new Thickness(e.Margin.Left, top, e.Margin.Right, e.Margin.Bottom);
        return e;
    }

    // ── how Bloom opens ─────────────────────────────────────────────────────────────────────────
    private void Opening(StackPanel page)
    {
        var s = Settings.Current;
        page.Children.Add(TutorialParts.Header(Tr("Bloom 여는 법", "How to Open Bloom"), Tr("Win 키와 Alt + Space를 함께 켜 두어도 됩니다.", "You can keep both the Win key and Alt + Space turned on.")));
        bool admin = env.AdminOffered;
        double scene = admin ? 132 : 156; // without the row under them the pictures take its room
        ThumbRow? adminRow = null;
        var grid = Under(new TileGrid(3, 9, 9), 18);
        PictureTile Tile(TutorialScene picture, string name, string about, bool on, Action<bool> set)
        {
            var t = new PictureTile(TutorialArt.For(picture, 178, scene), scene, name, about, TileMark.Switch, on, nameLines: 2);
            t.Toggled += v =>
            {
                set(v);
                Settings.Save();
            };
            grid.Add(t);
            return t;
        }
        var win = Tile(TutorialScene.OpenWin, Tr("Win 키로 열기", "Open with Win Key"), Tr("눌렀다 떼면 열림", "Press and release to open"), s.WinKey, v =>
        {
            SettingEffects.WinKey(host, v);
            if (adminRow is not null) adminRow.Off = !v; // nothing to open over an admin window with
        });
        string AltHint() => !env.Still && !Demo.On && host.AltSpaceStatus == "taken"
            ? Tr("다른 앱에서 사용 중", "In use by another app") : Tr("어디서나 열림", "Opens from anywhere");
        var alt = Tile(TutorialScene.OpenAltSpace, Tr("Alt + Space로 열기", "Open with Alt + Space"), AltHint(), s.AltSpace, v => SettingEffects.AltSpace(host, v));
        // Either switch asks Windows to register the shortcuts again.
        win.Toggled += _ => alt.About = AltHint();
        alt.Toggled += _ => alt.About = AltHint();
        Tile(TutorialScene.OpenAutostart, Tr("Windows 시작 시 실행", "Launch at Windows Startup"), Tr("로그인 시 트레이에서 실행", "Runs in the system tray at sign-in"), s.Autostart, SettingEffects.Autostart);
        page.Children.Add(grid);
        if (admin)
        {
            // the switch follows the outcome: a declined UAC prompt leaves it off
            adminRow = ThumbRow.Switched(TutorialArt.For(TutorialScene.ThumbAdmin, 64, 38), Tr("관리자 앱 위에서도 Win 키 사용", "Use Win Key Over Admin Apps"),
                Tr("켜면 Windows가 허락을 한 번 묻습니다", "Windows will ask for permission once when turned on"), s.WinKeyAdmin, async v =>
                {
                    bool now = await host.SetWinKeyAdmin(v, this);
                    // the row shown now: a page drawn again while Windows asked has a new one
                    if (adminRow?.Switch is { } sw) sw.On = now;
                });
            adminRow.Off = !s.WinKey;
            page.Children.Add(Under(adminRow, 12));
        }
        page.Children.Add(Under(TutorialParts.Note(Tr("Win+E 같은 다른 단축키도 그대로 됩니다. 나중에 설정의 단축키에서 바꿀 수 있습니다.", "Other shortcuts like Win+E still work as usual. You can change these later in Settings under Shortcuts.")), 14));
    }

    // ── how Bloom looks ─────────────────────────────────────────────────────────────────────────
    /// The height of the style pictures: with the three rows under them they fill the page.
    private const double StyleScene = 100;

    /// The choices of 설정 > 테마 a first run asks for, in the page's order and by its names.
    private void Looks(StackPanel page)
    {
        var s = Settings.Current;
        page.Children.Add(TutorialParts.Header(Tr("테마", "Theme"), Tr("고르면 바로 바뀝니다. 나중에 설정의 테마에서 바꿀 수 있습니다.", "Changes apply right away. You can change them later in Settings under Theme.")));
        var styles = new (string value, TutorialScene picture, string name)[]
        {
            (UiStyle.DefaultKey, TutorialScene.StyleDefault, Tr("기본", "Default")),
            (UiStyle.GlassKey, TutorialScene.StyleGlass, Tr("글래스", "Glass")),
            (UiStyle.LiquidKey, TutorialScene.StyleLiquid, Tr("리퀴드 글래스", "Liquid Glass")),
        };
        string style = UiStyle.Normalize(s.UiStyle);
        page.Children.Add(Under(TutorialParts.Label(Tr("스타일", "Style")), 18));
        var grid = new TileGrid(styles.Length, 9, 0);
        foreach (var (value, picture, name) in styles)
            grid.Add(new PictureTile(TutorialArt.For(picture, double.NaN, StyleScene), StyleScene, name, null, TileMark.Pick, value == style));
        grid.PickOne(i => SettingEffects.UiStyle(styles[i].value)); // every window repaints and this page is built again
        page.Children.Add(grid);

        string mode = s.Theme is "light" or "dark" ? s.Theme : "system";
        var picked = mode switch { "light" => TutorialScene.LookLight, "dark" => TutorialScene.LookDark, _ => TutorialScene.LookSystem };
        var modes = Choice(new Segmented([("system", Tr("시스템", "System")), ("light", Tr("밝게", "Light")), ("dark", Tr("어둡게", "Dark"))], mode), SettingEffects.Theme);
        page.Children.Add(Under(new ThumbRow(TutorialArt.For(picked, 64, 38), Tr("화면 모드", "Color Mode"), Tr("시스템은 Windows를 따라갑니다", "System follows Windows"), modes), 14));

        accentDots = AccentDots(s);
        accentRow = new ThumbRow(TutorialArt.For(TutorialScene.ThumbAccent, 64, 38), Tr("강조색", "Accent color"), null, accentDots);
        page.Children.Add(Under(accentRow, 6));
        page.Children.Add(Under(ThumbRow.Switched(TutorialArt.For(TutorialScene.ThumbGlass, 64, 38), Tr("유리 효과", "Glass Effect"),
            Tr("창 뒤가 살짝 비칩니다", "Slightly shows what's behind the window"), s.Transparency != "off", SettingEffects.Glass), 6));
    }

    // ── the home's features ─────────────────────────────────────────────────────────────────────
    /// A feature offered for the home's row: its command id, what it is for, and whether it starts on.
    private readonly record struct Tool(string Id, string About, bool On);

    private readonly Tool[] tools;
    private HashSet<string> picked = new(); // switched on for the home
    private HashSet<string> already = new(); // on the home when the window opened (switched off = taken out)
    private bool toolsDone;

    // file search and the AI chat start on only where what they need was found
    private Tool[] ToolTable() =>
    [
        new("cmd:quicklinks", Tr("단축어로 사이트 검색", "Search sites by keyword"), true),
        new("cmd:files", Tr("이름으로 찾기", "Find by name"), env.Everything),
        new("cmd:clipboard", Tr("복사한 것 다시 쓰기", "Reuse copied items"), true),
        new("cmd:timer", Tr("10분 타이머", "10-minute timer"), true),
        new("cmd:calendar", Tr("알림을 달력으로", "Reminders on calendar"), true),
        new("cmd:lens", Tr("화면 골라 묻기", "Select screen & ask"), true),
        new("cmd:space", Tr("디스크 정리", "Disk cleanup"), true),
        new("cmd:ai", Tr("AI에게 묻기", "Ask AI"), env.AnyProvider),
        new("cmd:inbox", Tr("AI 작업 기록", "AI task history"), false),
        new("cmd:record", Tr("영역을 MP4로", "Record area to MP4"), false),
        new("cmd:commands", Tr("상용구와 명령", "Snippets & commands"), false),
        new("cmd:layout", Tr("창 나란히 놓기", "Arrange windows"), false),
    ];

    /// The features this Bloom has, in tile order, each with its launcher entry.
    private IEnumerable<(Tool tool, SysEntry entry)> Offered()
    {
        foreach (var t in tools)
            if (Features.Shows(t.Id) && SystemItems.Find(t.Id) is { } e) yield return (t, e);
    }

    /// The tiles start from the home as it is: the features already in the favourites, or the default ones while the
    /// home is still empty (a first run).
    private void ResetTools()
    {
        already = tools.Where(t => Favorites.Has(t.Id)).Select(t => t.Id).ToHashSet();
        picked = Favorites.Current.Items.Count == 0 ? Offered().Where(o => o.tool.On).Select(o => o.tool.Id).ToHashSet() : new HashSet<string>(already);
    }

    /// The tiles into the favourites (once): the ones switched on go into the row, the ones switched off that were
    /// there come out.
    private void AddTools()
    {
        if (toolsDone) return;
        toolsDone = true;
        foreach (var id in already.Where(id => !picked.Contains(id))) Favorites.Remove(id);
        foreach (var (t, e) in Offered())
            if (picked.Contains(t.Id) && !Favorites.Has(t.Id))
                Favorites.Add(new Favorites.Entry { Id = e.Id, Kind = e.Kind, Title = e.Title, Subtitle = e.Subtitle, Target = e.Target });
    }

    /// The features switched on, in tile order.
    private List<SysEntry> HomeRow() => [.. Offered().Where(o => picked.Contains(o.tool.Id)).Select(o => o.entry)];

    private void HomeTools(StackPanel page)
    {
        page.Children.Add(TutorialParts.Header(Tr("홈에 둘 기능", "Features on Home"), Tr("켠 기능은 Bloom을 열면 바로 보입니다.", "Turned-on features appear right when you open Bloom.")));
        var grid = Under(new TileGrid(4, 8, 7), 14);
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        void Strip()
        {
            row.Children.Clear();
            var on = HomeRow();
            for (int i = 0; i < on.Count; i++) row.Children.Add(HomeIcon(on[i].Glyph, first: i == 0, gap: i == 0 ? 0 : 9));
        }
        foreach (var (tool, entry) in Offered())
        {
            string id = tool.Id;
            var tile = new PictureTile(TutorialArt.For(TutorialArt.Home(id)!.Value, 132, 46), 46, entry.Title, tool.About, TileMark.Badge, picked.Contains(id), small: true);
            tile.Toggled += v =>
            {
                if (v) picked.Add(id);
                else picked.Remove(id);
                if (id == AskAi) askAiMoved = true;
                Strip(); // the row under the tiles is the home as it will be
            };
            grid.Add(tile);
        }
        page.Children.Add(grid);

        var label = new TutorialParts.EvenLines(Theme.T(Hangul.KeepAll(Tr("홈에 보일 줄", "Home row")), 11.5, Theme.P.TextFaint), 14, 2)
        {
            Width = 52,
            Margin = new Thickness(0, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var strip = new DockPanel { LastChildFill = false };
        DockPanel.SetDock(label, Dock.Left);
        strip.Children.Add(label);
        strip.Children.Add(row);
        Strip();
        page.Children.Add(Under(new SmoothBorder
        {
            CornerRadius = Radii.Raised,
            Background = Theme.P.Card,
            BorderBrush = Theme.P.CardLine,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 6, 12, 6),
            MinHeight = 44,
            Child = strip,
        }, 8));
        // only while Bloom's built-in Everything is the one that finds files and its service is not running yet; like the
        // add-ons it is held until the last button, which asks Windows once
        if (host.AllDrivesOffered)
            page.Children.Add(Under(ThumbRow.Switched(null, Host.AllDrivesLabel, Tr("마칠 때 관리자 승인 창이 한 번 뜹니다.", "An administrator prompt appears once when you finish."),
                Choices.AllDrives, v => Choices.AllDrives = v), 8));
        page.Children.Add(Under(TutorialParts.Note(Tr("나중에 런처에서 Ctrl+K로 빼거나 끌어서 순서를 바꿀 수 있습니다.", "Later in the launcher, press Ctrl+K to remove items or drag to reorder.")), 8));
    }

    /// A feature's icon as the home's row shows it; the first is the chosen one, on the row's lighter plane.
    private static FrameworkElement HomeIcon(char glyph, bool first, double gap)
    {
        const double size = 26, past = 3; // from the icon to the plane's edge
        var g = new Grid { Width = size, Height = size, Margin = new Thickness(gap, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var icon = Icons.Tile(glyph, false, size);
        if (first)
        {
            g.Children.Add(new SmoothBorder { Background = Theme.P.Selected, CornerRadius = new CornerRadius(9), Margin = new Thickness(-past) });
            SelectedTone.Set(icon, true);
        }
        g.Children.Add(icon);
        return g;
    }
}
