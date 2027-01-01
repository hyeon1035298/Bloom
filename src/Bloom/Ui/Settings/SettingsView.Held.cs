using System;
using Bloom.Core;
using Bloom.Native;
using Bloom.Search;

namespace Bloom.Ui;

/// What in Windows keeps a setting from showing just now, said right under it: energy saver rests the animations and the
/// glass, and Windows' own 투명 효과 turned off leaves no glass.
internal sealed partial class SettingsView
{
    /// As the open page has it, so that only a change of it builds the page again.
    private (bool Saving, bool Clear) held;

    private static (bool Saving, bool Clear) HeldNow => (SystemEffects.Saving, SystemEffects.TransparencyOn);

    private void OnWindowsEffects(object? sender, EventArgs e)
    {
        if (held != HeldNow) Follow(() => current is "theme" or "motion" && lastFilter.Length == 0, true);
    }

    /// Under 유리 효과, while it is on.
    private void GlassHeld(bool glass, string filter)
    {
        if (Searched(filter) || pageKey != current) return;
        held = HeldNow;
        if (!glass) return;
        if (held.Saving)
            HeldLine(Tr("절전 모드라 유리 효과 꺼짐", "Glass effect is off in energy saver"),
                Tr("Windows의 절전 모드나 배터리 절약 모드가 꺼지면 다시 나옵니다", "The glass effect returns when Windows energy saver or battery saver turns off"), "powersleep", filter);
        else if (!held.Clear)
            HeldLine(Tr("Windows 투명 효과 꺼짐", "Windows transparency effects are off"),
                Tr("Windows의 투명 효과를 켜야 유리 효과가 나옵니다", "The glass effect needs Windows transparency effects on"), "colors", filter);
    }

    /// Under 애니메이션, unless 끄기 is chosen.
    private void MotionHeld(bool moves, string filter)
    {
        if (Searched(filter) || pageKey != current) return;
        held = HeldNow;
        if (moves && held.Saving)
            HeldLine(Tr("절전 모드라 애니메이션 멈춤", "Animations are paused in energy saver"),
                Tr("Windows의 절전 모드나 배터리 절약 모드가 꺼지면 다시 움직입니다", "Animations resume when Windows energy saver or battery saver turns off"), "powersleep", filter);
    }

    /// `page`: the page of Windows' settings that changes it.
    private void HeldLine(string why, string tip, string page, string filter)
    {
        void Open() => Launch.Open("ms-settings:" + page);
        indenting = true;
        Add(why, Hover(tip), RowButton(Tr("Windows 설정 열기", "Open Windows settings"), Open), Open, null, filter);
        indenting = false;
    }
}
