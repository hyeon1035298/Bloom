using System;

namespace Bloom.Ui;

/// 설정 > 일반 > 모양 > 스타일: how Bloom draws its windows. The default style is Bloom's own look; 이슬 (dew) gives
/// every place of one role the same corner radius (Radii) and makes short controls capsules. A value the settings
/// file holds that is neither (a newer Bloom's, a typo) reads as the default, so nothing breaks on it.
internal static class UiStyle
{
    public const string DefaultKey = "default", DewKey = "dew";

    /// The style a stored value names: dew, or the default for anything else.
    public static string Normalize(string? value) => value == DewKey ? DewKey : DefaultKey;

    public static bool IsDew(string? value) => Normalize(value) == DewKey;

    /// The style the settings name now.
    public static bool Dew => IsDew(Core.Settings.Current.UiStyle);

    /// The style changed, raised after Theme.Changed has run (colours repainted, windows that rebuild on it rebuilt).
    /// A window that builds its shapes once (frames, radii, chrome) and should follow a switch while open subscribes
    /// here; one that does not keeps the shapes it was built with until it is built again.
    public static event Action? Changed;

    internal static void RaiseChanged()
    {
        Restyles.All(); // what was built once and kept (IStyled), before the windows that subscribe rebuild theirs
        Changed?.Invoke();
    }
}
