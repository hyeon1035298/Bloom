using Bloom.Core;

namespace Bloom.App;

/// The settings changed in more than one place (설정, the tour, the clipboard's 켜기) and what each change does: every
/// method sets the value, saves it and applies it, so the places cannot drift apart.
internal static class SettingEffects
{
    /// Win 키로 열기: the key's hook follows.
    public static void WinKey(Host host, bool on)
    {
        Settings.Current.WinKey = on;
        Settings.Save();
        host.ApplyHotkeys();
    }

    /// Alt + Space로 열기: the hotkey follows.
    public static void AltSpace(Host host, bool on)
    {
        Settings.Current.AltSpace = on;
        Settings.Save();
        host.ApplyHotkeys();
    }

    /// Windows 시작 시 실행: the Run entry (which a dev copy leaves alone, Autostart.Set) and the earlier start at
    /// sign-in for a taskbar add-on (LogonTask) follow.
    public static void Autostart(bool on)
    {
        Settings.Current.Autostart = on;
        Settings.Save();
        App.Autostart.Set(on);
        LogonTask.SyncLater();
    }

    /// 테마: every window repaints.
    public static void Theme(string theme)
    {
        Settings.Current.Theme = theme;
        Settings.Save();
        Ui.Theme.Apply(theme);
    }

    /// 스타일: every window repaints (Theme.Changed), then UiStyle.Changed tells the windows that subscribe to it to
    /// rebuild the shapes they build once. An unknown value is kept as the default.
    public static void UiStyle(string style)
    {
        var s = Settings.Current;
        s.UiStyle = Ui.UiStyle.Normalize(style);
        Settings.Save();
        Ui.Theme.Apply(s.Theme);
        Ui.UiStyle.RaiseChanged();
    }

    /// 게이지 모양: what is kept out of sight sees by the repaint that it has to be drawn again, and what is open is drawn at once.
    public static void Gauges(string shape)
    {
        var s = Settings.Current;
        s.GaugeShape = shape;
        Settings.Save();
        Ui.Theme.Apply(s.Theme);
        Ui.Restyles.All();
    }

    /// 유리 효과: every window repaints with or without the see-through.
    public static void Glass(bool on)
    {
        var s = Settings.Current;
        s.Transparency = on ? "system" : "off";
        Settings.Save();
        Ui.Theme.Apply(s.Theme);
    }

    /// 클립보드 기록: its shortcut is registered or let go with it.
    public static void ClipHistory(Host host, bool on)
    {
        Settings.Current.ClipHistory = on;
        Settings.Save();
        host.ApplyHotkeys();
    }
}
