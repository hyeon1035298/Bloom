using System;

namespace Bloom.Ui;

/// 설정 > 일반 > 모양 > 스타일: how Bloom draws its windows, 기본 or 글래스. Where the two differ are the values each has
/// (StyleForm, Palette); what the windows hold and how it lies is the same. A value the settings file holds that is neither
/// (a newer Bloom's, a typo) reads as the default, so nothing breaks on it; "pebble", which a settings file may still hold,
/// reads as 글래스, whose own key is "dew".
internal static class UiStyle
{
    public const string DefaultKey = "default", GlassKey = "dew";

    /// Every style's key, in the order the settings show them.
    public static readonly string[] Keys = [DefaultKey, GlassKey];

    /// The style a stored value names: the default for anything that is no style's key.
    public static string Normalize(string? value) => value is GlassKey or "pebble" ? GlassKey : DefaultKey;

    /// The style the settings name now, as its key: for what is drawn once and kept by what it shows.
    public static string Key => Normalize(Core.Settings.Current.UiStyle);

    /// The style changed, raised after Theme.Changed has run (colours repainted, windows that rebuild on it rebuilt).
    /// A window that builds its shapes once (frames, radii, chrome) and should follow a switch while open subscribes
    /// here; one that does not keeps the shapes it was built with until it is built again.
    public static event Action? Changed;

    internal static void RaiseChanged()
    {
        Theme.P.FollowStyle();
        Restyles.All(); // what was built once and kept (IStyled), before the windows that subscribe rebuild theirs
        Changed?.Invoke();
    }
}
