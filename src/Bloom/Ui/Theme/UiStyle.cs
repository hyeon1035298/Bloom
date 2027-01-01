using System;

namespace Bloom.Ui;

/// The visual style does not change the saved home. Older settings can still call Glass "pebble".
internal static class UiStyle
{
    public const string DefaultKey = "default", GlassKey = "dew", LiquidKey = "liquid";

    /// Every style's key, in the order the settings show them.
    public static readonly string[] Keys = [DefaultKey, GlassKey, LiquidKey];

    /// The style a stored value names: the default for anything that is no style's key.
    public static string Normalize(string? value) => value switch
    {
        LiquidKey => LiquidKey,
        GlassKey or "pebble" => GlassKey,
        _ => DefaultKey,
    };

    public static bool IsGlass(string key) => key is GlassKey or LiquidKey;
    public static bool Liquid => Key == LiquidKey;
    public static bool Lit => Liquid && Theme.Acrylic && !Theme.P.ContrastTheme;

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
