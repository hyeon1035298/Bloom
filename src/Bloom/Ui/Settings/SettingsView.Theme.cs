using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using Bloom.Addons;
using Bloom.Ai;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// 설정 > 테마: everything that changes how Bloom looks, on one page: its style and colours, how clear its windows are, its
/// sizes, how its gauges and the AI usage are drawn, and the favourites' icons.
internal sealed partial class SettingsView
{
    private static string ThemeLook => Tr("스타일과 색", "Style and Color");
    internal static string ThemeClear => Tr("투명도", "Transparency");
    private static string ThemeUsage => Tr("AI 사용량", "AI Usage");

    private void PageTheme(Settings s, string filter)
    {
        if (!Page("theme", Tr("테마", "Theme"), G.Palette, filter)) return;
        StyleRows(s, filter);
        Choice(Tr("화면 모드", "Color Mode"), Unsaid(Tr("시스템은 Windows의 밝기 설정을 따릅니다", "System follows your Windows theme setting")),
            new[] { ("system", Tr("시스템", "System")), ("light", Tr("밝게", "Light")), ("dark", Tr("어둡게", "Dark")) }, s.Theme,
            SettingEffects.Theme, filter);
        AccentRows(s, filter);

        Header(ThemeClear);
        ClearRows(s, filter);

        Header(Tr("크기", "Size"));
        SizeRows(s, filter);

        Header(Tr("게이지", "Gauge"));
        Pictures(Tr("게이지 모양", "Gauge Style"), Unsaid(Tr("타이머, 사용량, 재생 위치 등에서 얼마나 찼는지 보여 주는 선입니다. 애드온도 함께 바뀝니다", "The line showing how full something is, like timers, usage, and playback position. Add-ons use the same style")),
            [.. GaugeShapes.All.Select(g => (GaugeShapes.Key(g), GaugeShapes.Name(g), AddonPictures.Gauge(g)))], GaugeShapes.Key(GaugeShapes.Now), SettingEffects.Gauges, filter);

        Header(ThemeUsage);
        Choice(Tr("보여 줄 값", "Display Value"), Unsaid(Tr("쓴 만큼(32%) 또는 남은 만큼(68% 남음)으로 표시합니다", "Shows used (32%) or remaining (68% left)")),
            new[] { ("used", Tr("쓴 만큼", "Used")), ("left", Tr("남은 만큼", "Remaining")) }, s.UsageLeft ? "left" : "used", v =>
            {
                s.UsageLeft = v == "left";
                UsageExport.Changed();
                host.Window.Refresh(true);
            }, filter);
        UsageShapeRows(filter);
        UsageLayoutRow(filter);
        UsageLogoRow(null, Unsaid(Tr("고른 아이콘 파일을 원래 색이나 단색으로 표시하며 홈 카드와 작업표시줄에 함께 씁니다", "Use the selected icon file in original color or monochrome across Home cards and the taskbar")), filter);
        // the taskbar draws its usage in a style of its own, set on its page
        if (AddonHub.Taskbar.Schema?["usage.shape"] is not null)
            Add(Tr("작업표시줄 사용량 모양", "Usage style on the taskbar"), null, null, () => GoGroup("taskbar", TrayTitle, UsageShapeTitle), null, filter);

        FavoriteIcons(s, filter);
    }

    /// The name of the taskbar's own usage style on its page.
    private static string? UsageShapeTitle => AddonHub.Taskbar.Schema is { } schema ? AddonEasy.Of(schema, "usage.shape")?.Title ?? schema["usage.shape"]?.Split().name : null;

    /// 유리 효과 and, while it is on, how clear the windows and the cards on them are.
    private void ClearRows(Settings s, string filter)
    {
        bool glass = s.Transparency != "off";
        string effectTitle = Tr("유리 효과", "Glass Effect");
        SwitchRow(effectTitle, Unsaid(Tr("Windows 투명 효과를 따릅니다. 끄면 단색 배경입니다.", "Follows Windows transparency effects. Uses a solid background when turned off.")), glass, v =>
        {
            SettingEffects.Glass(v);
            RebuildSoon(); // the two levels show only with it on
        }, filter);
        GlassHeld(glass, filter);
        void Levels()
        {
            Level(Tr("창 투명도", "Window Transparency"), Unsaid(Tr($"클수록 뒤 화면이 더 비칩니다. {GlassLook.Frosted}%를 넘으면 흐림이 약해져 뒤 글자도 또렷하게 보입니다", $"Higher values let more of the background show through. Above {GlassLook.Frosted}%, the blur fades and text behind shows clearly")),
                s.GlassTransparency, GlassLook.Least, GlassLook.Most, 5, v => $"{v}%", v =>
                {
                    s.GlassTransparency = v;
                    Theme.FollowGlass();
                }, filter, kept: () => Dispatcher.BeginInvoke(RebuildInPlace)); // how clear the cards may be follows
            // the same setting as in 홈 편집: at the style's own it follows the style
            var (own, most) = Theme.P.CardClear;
            Level(Tr("카드 투명도", "Card transparency"), Hover(Tr("모든 창의 카드에 적용됩니다. 글자가 읽히는 선에서 멈춥니다", "Applies to cards in every window. Stops while text is still readable")),
                Math.Min(s.CardTransparency ?? own, most), 0, Math.Max(1, most), 5, v => $"{v}%", v =>
                {
                    s.CardTransparency = v == own ? null : v;
                    Theme.P.FollowGlass();
                }, filter, mark: own);
        }
        if (glass) Levels();
        else Behind(Tr("유리 효과를 먼저 켜세요", "Turn on Glass Effect first"), () => GoGroup("theme", ThemeClear, effectTitle), filter, Levels);
    }

    /// The size of everything, of the launcher's window and of the titles in Bloom's small windows.
    private void SizeRows(Settings s, string filter)
    {
        var inv = CultureInfo.InvariantCulture;
        Choice(Tr("글자와 창 크기", "Text and Window Size"), Hover(Tr("런처, 도구 창, AI 채팅, 설정 창을 함께 조절합니다 (런처에서 Ctrl+= / Ctrl+- / Ctrl+0)", "Scales Launcher, tool windows, AI chat, and Settings together (Ctrl+= / Ctrl+- / Ctrl+0 in Launcher)")),
            Theme.Scales.Select(x => (x.ToString(inv), $"{x * 100:0}%")).ToArray(), Theme.Scale.ToString(inv), v => Theme.SetScale(double.Parse(v, inv)), filter);
        string sizeTitle = Tr("런처 창 크기", "Launcher Window Size");
        int wide = s.HomeSidebarHidden ? s.Width : Math.Max(s.Width, Launcher.SidebarFrom); // as wide as the open sidebar has it
        var at = Here(sizeTitle);
        void ResetSize()
        {
            var (w, h) = (s.Width, s.Height);
            host.Window.ResetSize();
            if ((w, h) != (s.Width, s.Height)) History.Did(at, () => host.Window.SetSize(w, h));
            Build(lastFilter); // the size on the line
        }
        var reset = ToolUi.TextButton(Tr("기본 크기로 되돌리기", "Reset to Default Size"), ResetSize);
        reset.VerticalAlignment = VerticalAlignment.Center;
        Add(sizeTitle,
            Hover(Tr($"지금 {wide} × {s.Height}, 기본 {Settings.DefaultWidth} × {Settings.DefaultHeight}. 런처의 가장자리나 모서리를 끌어서 바꿉니다", $"Current {wide} × {s.Height}, default {Settings.DefaultWidth} × {Settings.DefaultHeight}. Drag the edges or corners of Launcher to resize"), $"{wide} × {s.Height}"),
            reset, ResetSize, null, filter);
        Choice(Tr("미니앱 제목", "Mini app titles"), Unsaid(Tr("제목 크기를 바꿔도 버튼과 내용 위치는 바뀌지 않습니다.", "Changing the title size keeps buttons and content in place.")),
            [("none", Tr("숨김", "Hidden")), ("small", Tr("작게", "Small")), ("large", Tr("크게", "Large"))],
            s.ToolTitleSize, v => s.ToolTitleSize = v, filter, kept: () => host.Tools?.RefreshNameSizes());
    }

    /// The icons drawn for favourites in place of the apps' own.
    private void FavoriteIcons(Settings s, string filter)
    {
        Header(Tr("즐겨찾기 아이콘", "Favorite Icons"));
        Choice(Tr("아이콘 스타일", "Icon Style"), Unsaid(Tr("그림 아이콘 배경", "Glyph icon background")),
            new[] { ("soft", Tr("부드러운 장미색", "Soft Rose")), ("tile", Tr("중립색", "Neutral")), ("card", Tr("카드", "Card")), ("black", Tr("검정", "Black")) }, s.IconStyle, v =>
            {
                s.IconStyle = v;
                host.Window.Refresh(true);
            }, filter);
        int favs = Favorites.All().Count(), monos = Favorites.MonoCount;
        Add(Tr("그림 아이콘 만들기", "Generate Glyph Icons"), Hover(Tr($"즐겨찾기 {favs}개에 이름에 맞는 그림과 검정 바탕, 강조색을 적용합니다. 폴더 안의 항목도 포함됩니다.", $"Applies matching glyphs, a black background, and your accent color to {favs} favorites, including items inside folders."), Tr($"즐겨찾기 {favs}개에 적용", $"Applies to {favs} favorites")), null, favs == 0 ? null : () =>
        {
            host.Engine.MakePictureIcons();
            host.Window.Refresh(true);
            Build(lastFilter);
        }, null, filter);
        Add(Tr("AI로 아이콘 그리기", "Generate Icons with AI"), drawing ?? Hover(Tr($"즐겨찾기 {favs}개 아이콘을 AI로 생성합니다. 사용량 {favs}회.", $"Generates icons for {favs} favorites using AI. Uses {favs} requests."), Tr($"사용량 {favs}회", $"Uses {favs} requests")), null, favs == 0 || drawing is not null ? null : async () =>
        {
            drawing = Tr("그리는 중…", "Generating…");
            Build(lastFilter);
            // `drawing` outlives this window (a new one shows the progress line); a closed one is not built again
            try
            {
                await host.Engine.DrawAllIcons((d, n, bad) =>
                {
                    drawing = d < n ? Tr($"그리는 중… {d}/{n}", $"Generating… {d}/{n}") + (bad > 0 ? Tr($", 실패 {bad}", $", {bad} failed") : "") : null;
                    Follow(() => true, true); // not under a field being typed in or a slider held on another page
                    host.Window.Refresh(true);
                });
            }
            catch (Exception e)
            {
                Log.Error("draw all icons", e);
            }
            finally
            {
                drawing = null;
                Follow(() => true, true);
            }
        }, null, filter);
        if (monos > 0)
            Add(Tr("원래 아이콘으로 되돌리기", "Restore Original Icons"), Hover(Tr($"그림 아이콘 {monos}개를 원래 앱 아이콘으로 복원합니다.", $"Restores {monos} custom icons to their original app icons."), Tr($"그림 아이콘 {monos}개", $"{monos} glyph icons")), null, () =>
            {
                Favorites.ClearMono();
                host.Window.Refresh(true);
                Build(lastFilter);
            }, null, filter);
    }
}
