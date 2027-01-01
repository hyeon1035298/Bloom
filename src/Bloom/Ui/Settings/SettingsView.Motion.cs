using System.Globalization;
using Bloom.Addons;
using Bloom.Core;

namespace Bloom.Ui;

/// 설정 > 애니메이션: how much Bloom and its add-ons move, and what the taskbar moves by itself.
internal sealed partial class SettingsView
{
    private void PageMotion(Settings s, string filter)
    {
        string title = Tr("애니메이션", "Animations");
        if (!Page("motion", title, '\uE768', filter)) return;
        var inv = CultureInfo.InvariantCulture;
        Header(Tr("Bloom과 애드온", "Bloom and Add-ons"));
        Pictures(title, Hover(Tr("줄이기는 나타나고 사라지기만, 끄기는 움직임 없음", "Reduced fades in and out only, off has no motion")),
            [
                ("system", Tr("시스템", "System"), AddonPictures.Animation("system")), ("on", Tr("켜기", "On"), AddonPictures.Animation("on")),
                ("reduced", Tr("줄이기", "Reduced"), AddonPictures.Animation("reduced")), ("off", Tr("끄기", "Off"), AddonPictures.Animation("off")),
            ], s.Animation, v =>
            {
                s.Animation = v;
                Motion.Refresh();
                if (held.Saving) RebuildSoon(); // its line goes with 끄기
            }, filter);
        MotionHeld(s.Animation != "off", filter);
        Choice(Tr("초당 애니메이션 횟수", "Animation Frame Rate"), Hover(Tr("낮출수록 GPU와 CPU를 덜 씁니다", "Lower frame rates use less GPU and CPU")),
            [("30", Tr("30회", "30 FPS")), ("60", Tr("60회", "60 FPS")), ("0", Tr("최대", "Max"))], s.AnimationFps is 30 or 60 ? s.AnimationFps.ToString(inv) : "0", v => s.AnimationFps = int.Parse(v, inv), filter);
        TaskbarMotion(s, filter);
    }

    /// The motion among the taskbar add-on's settings, while it is on. The lines are on its page too, where a search finds
    /// them, so here they stand on the open page alone.
    private void TaskbarMotion(Settings s, string filter)
    {
        var addon = AddonHub.Taskbar;
        if (Searched(filter) || !s.AddonsOn.Contains(addon.Id) || addon.Schema is not { } schema || addon.Values is not { } values) return;
        Header(Tr("작업표시줄", "Taskbar"));
        foreach (string key in new[] { "autohide.slide", "island.morph", "autohide.animation" }) SchemaRow(schema, values, key, filter);
        // only the compatibility mode uses Windows' own notification centre in place
        if (WindowsPanelNote(values.TaskbarRoute, "tray.centerStill") is null) SchemaRow(schema, values, "tray.centerStill", filter);
    }

    /// The lines are being looked through rather than shown: a line that stands on two pages is then left to one of them.
    private bool Searched(string filter) => collected is not null || filter.Length > 0;
}
