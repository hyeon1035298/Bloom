using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Bloom.Addons;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Native;
using Bloom.Search;

namespace Bloom.Ui;

/// The bar and what is on it besides the folders.
internal sealed partial class TaskbarEditSheet
{
    /// 크기's slider: the taskbar's height (px). Its icons keep the share of it they have.
    private const int Lowest = 40, Highest = 64;

    private void Bar(TaskbarEditRows rows)
    {
        Head(rows, G.Screen, NameOf("bar", ""));
        string look = TaskbarLooks.Of(Schema, Values);
        rows.Pictures(Tr("완성된 모양", "Finished looks"),
        [
            (TaskbarLooks.Now, Tr("지금 모양", "Current look"), LookPicture(Values.Text("start.mode"), Values.Bool("usage.enabled"), Values.Bool("media.enabled"), !Values.Bool("tray.hideVolume"), 18)),
            (TaskbarLooks.Quiet, Tr("조용하게", "Calm"), LookPicture("bloom", false, false, false, 18)),
            (TaskbarLooks.Full, Tr("한눈에 다", "Everything"), LookPicture("bloom", true, true, true, 18)),
            (TaskbarLooks.Windows, Tr("Windows처럼", "Like Windows"), LookPicture("windows", false, false, true, 14)),
        ], look, v => edit.Change(TaskbarEditHistory.Look, () =>
        {
            edit.BackToFound(TaskbarLooks.Keys);
            if (v != TaskbarLooks.Now) TaskbarLooks.Apply(v, Schema, Values);
        }, again: true));
        Size(rows);
        Level(rows, Tr("둥글기", "Roundness"), "pill.cornerRadius");
        Choice(rows, Tr("배경", "Background"), "pill.style");
        Place(rows);
        Choice(rows, Tr("정렬", "Align"), "pill.align");
        Fine(rows);
    }

    private void Size(TaskbarEditRows rows)
    {
        if (Schema["size.enabled"] is null) return;
        bool own = Values.Bool("size.enabled");
        var windows = TaskbarMap.Sizes.First(s => s.key == "m");
        int height = own ? Values.Int("size.taskbarHeight") : windows.height, icon = own ? Values.Int("size.iconSize") : windows.icon;
        int least = Schema["size.iconSize"]?.Min ?? 16, most = Schema["size.iconSize"]?.Max ?? 48;
        rows.Level(Tr("크기", "Size"), height, Lowest, Highest, 1, n => $"{n} px", n => edit.Change("size", () =>
        {
            Values.Set("size.enabled", true);
            Values.Set("size.taskbarHeight", n);
            Values.Set("size.iconSize", Math.Clamp((int)Math.Round((double)icon * n / Math.Max(1, height)), least, most));
        }));
    }

    /// The edge of the screen this taskbar is on.
    private void Place(TaskbarEditRows rows)
    {
        if (Schema["pill.edge"] is null || edit.Layout is not { } l) return;
        rows.Choice(Tr("자리", "Position"), [("top", Tr("위", "Top")), ("bottom", Tr("아래", "Bottom")), ("left", Tr("왼쪽", "Left")), ("right", Tr("오른쪽", "Right"))], TaskbarMap.EdgeName(l.Edge), v => edit.Change("edge", () =>
        {
            var screens = MonitorNames.Read();
            var (x, y) = (l.Taskbar.X + l.Taskbar.Width / 2, l.Edge == 1 ? l.Bounds.Y + l.Bounds.Height - 1 : l.Bounds.Y);
            var on = screens.FirstOrDefault(s => x >= s.X && y >= s.Y && x < s.X + s.Width && y < s.Y + s.Height);
            TaskbarMap.Move(Values, on, screens, v switch { "top" => 1, "left" => 3, "right" => 4, _ => 2 });
        }));
    }

    /// A finished look: the bar, its start button, two apps, what else is on it and the clock.
    private static Func<bool, FrameworkElement> LookPicture(string start, bool usage, bool song, bool tray, double height) => on =>
    {
        const double Middle = 22;
        var p = new Pic(on).Box(1, Middle - height / 2, 70, height, height / 2, 0.1).Outline(1, Middle - height / 2, 70, height, height / 2, alpha: 0.35);
        double x = 8; // each thing's left end
        if (start == "windows") p.Windows(x + 4, Middle, 3.4, 0.8);
        else if (start == "bloom") p.Flower(x + 4, Middle, 1.7);
        if (start != "hidden") x += 11;
        for (int i = 0; i < (usage && song ? 1 : 2); i++, x += 8.5) p.Box(x, Middle - 3, 6, 6, 1.8, 0.75);
        if (usage)
        {
            p.Acc(x + 0.5, Middle - 3.5, 2.4, 7, 1.2).Box(x + 4.4, Middle - 1.2, 5, 2.4, 1.2, 0.6);
            x += 12;
        }
        if (song) p.Dot(x + 2.4, Middle, 2.4, 0.6).Box(x + 6, Middle - 1, 4, 2, 1, 0.4);
        if (tray) p.Dot(51.5, Middle, 1.2, 0.6).Dot(54.9, Middle, 1.2, 0.6);
        return p.Text("9:41", 62.5, Middle, 5.5, width: 14).Done();
    };

    private void Start(TaskbarEditRows rows)
    {
        PieceHead(rows, "start");
        Drawn(rows, Tr("시작 버튼", "Start button"), "start.mode", but: "hidden");
        Toggle(rows, Tr("Windows 검색 숨기기", "Hide Windows Search"), null, "search.hidden");
        Fine(rows);
    }

    private void Clock(TaskbarEditRows rows)
    {
        PieceHead(rows, "clock");
        Drawn(rows, Tr("시계", "Clock"), "tray.clock", but: "hidden");
        Choice(rows, Tr("시간 표시", "Time format"), "tray.clockFormat");
        Fine(rows);
    }

    private void Song(TaskbarEditRows rows)
    {
        PieceHead(rows, "media");
        Level(rows, Tr("제목 최대 길이", "Longest title"), "media.maxWidth");
        rows.Note(Tr("재생 중인 곡이 있을 때만 작업표시줄에 나옵니다.", "Shown on the taskbar only while something is playing."));
        Fine(rows);
    }

    private void Usage(TaskbarEditRows rows)
    {
        PieceHead(rows, "usage");
        UsageLook(rows);
        Level(rows, Tr("앱과의 간격", "Gap from apps"), "usage.gapBefore");
        var opens = new List<(string, char, bool, Action<bool>)>();
        void Opens(string key, string name, char glyph)
        {
            if (Schema[key] is not null) opens.Add((name, glyph, Values.Bool(key), on => edit.Change(key, () => Values.Set(key, on))));
        }
        Opens("usage.sessions", Tr("세션 목록", "Session list"), G.Chat);
        Opens("usage.chat", Tr("채팅", "Chat"), G.Send);
        if (opens.Count > 0) rows.Keys(Tr("누르면 열리는 창", "Opens on click"), opens);
        Fine(rows);
    }

    /// How the usage is drawn, on the taskbar and its island alike.
    private void UsageLook(TaskbarEditRows rows)
    {
        if (!UsageExport.On)
            rows.Button(Tr("사용량 파일 내보내기 꺼짐", "Usage file export is off"), null, Tr("켜기", "Turn On"), () => edit.Change("usage.export", () => UsageExport.Set(true), again: true));
        if (Schema["usage.shape"] is { } shapes)
            rows.Pictures(Tr("사용량 모양", "Usage style"), shapes.Options.Select(o => (o.Value, OptionName("usage.shape", o), UsagePicture(o.Value))).ToArray(), Values.Text("usage.shape"), v => edit.Change("usage.shape", () => Values.Set("usage.shape", v)));
        rows.Choice(Tr("이름표", "Label"), [("none", Tr("없음", "None")), ("name", Tr("이름", "Name")), ("plan", Tr("요금제", "Plan"))], Settings.Current.UsageTag is "name" or "plan" ? Settings.Current.UsageTag : "none", v => edit.Change("usage.tag", () =>
        {
            Settings.Current.UsageTag = v;
            UsageExport.Changed();
        }));
        rows.Choice(Tr("아이콘 색", "Icon color"), [("brand", Tr("원래 색", "Original color")), ("mono", Tr("단색", "Single color"))], Settings.Current.UsageLogo == "mono" ? "mono" : "brand", v => edit.Change("usage.logo", () =>
        {
            SettingsView.SetUsageLogo(v, Values);
            edit.Host.Window.Refresh(true);
        }, again: true));
    }

    /// The usage in a shape as the taskbar draws it, at its own size in the option's picture.
    private Func<bool, FrameworkElement> UsagePicture(string shape) => _ =>
    {
        var usage = TaskbarPieceArt.Usage(shape, edit.View == TaskbarView.Island);
        usage.HorizontalAlignment = HorizontalAlignment.Center;
        usage.VerticalAlignment = VerticalAlignment.Center;
        return new Grid { Width = PictureChoice.ArtWidth, Height = PictureChoice.ArtHeight, Children = { usage } };
    };

    /// One of the tray's icons. Which of them show is the chips' over these lines.
    private void Tray(TaskbarEditRows rows, string part, string name)
    {
        if (TaskbarPiece.Of(edit.View, Schema, part) is null) Head(rows, G.App, NameOf(part, name));
        else PieceHead(rows, part);
        if (part == "tray.app") rows.Button(Tr("다른 프로그램의 아이콘입니다", "This icon belongs to another program"), null, Tr("Windows 설정", "Windows Settings"), () => Launch.Open("ms-settings:taskbar"));
        if (part == "tray.bell")
            rows.Toggle(Tr("새 알림이 있을 때만", "Only for new notifications"), null, Values.Text("tray.bell") == "whenNew", on => edit.Change("tray.bell", () => Values.Set("tray.bell", on ? "whenNew" : "shown")));
        Fine(rows);
    }

    /// Another add-on's own place on the taskbar: its settings are on its page.
    private void OtherAddon(TaskbarEditRows rows, string id)
    {
        Head(rows, G.Plug, NameOf("tray.addon", id));
        if (Owner(id) is not null)
            rows.Button(Tr("이 아이콘 설정은 애드온 페이지에 있습니다", "This icon's settings are on its add-on page"), null, Tr("설정 열기", "Open settings"), () => edit.Leave(SettingsView.AddonPageKey(id)));
    }

    private static Addon? Owner(string id) => AddonHub.All.FirstOrDefault(a => a.Id == id);
}
