using System;
using System.Linq;
using System.Security;

namespace Bloom.Native;

/// What a network's security asks of its password, and Windows' description of a connection to it.
internal static class WifiProfile
{
    /// From DOT11_AUTH_ALGORITHM and DOT11_CIPHER_ALGORITHM.
    public static WifiSecurity SecurityOf(int auth, int cipher) => (auth, cipher) switch
    {
        (1 /* open */, 0 /* none */) => WifiSecurity.Open,
        (10 /* OWE */, _) => WifiSecurity.EnhancedOpen,
        (7 /* RSNA with a password */, 4 /* CCMP */) => WifiSecurity.Wpa2,
        (9 /* WPA3 SAE */, _) => WifiSecurity.Wpa3,
        _ => WifiSecurity.Other,
    };

    public static bool NeedsPassword(WifiSecurity security) => security is WifiSecurity.Wpa2 or WifiSecurity.Wpa3;

    /// Whether a password can be right by its form, to tell before connecting.
    public static bool Accepts(WifiSecurity security, string password) => security switch
    {
        WifiSecurity.Open or WifiSecurity.EnhancedOpen => password.Length == 0,
        WifiSecurity.Wpa2 => password.Length is >= 8 and <= 63 && !password.AsSpan().ContainsAnyExceptInRange(' ', '~') || IsRawKey(password),
        WifiSecurity.Wpa3 => password.Length > 0,
        _ => false,
    };

    /// The key itself instead of the words it is made from.
    private static bool IsRawKey(string password) => password.Length == 64 && password.All(char.IsAsciiHexDigit);

    /// The connection as Windows takes it (WLAN_profile). It has the password in it: never log it. `ssid`: in hex.
    public static string Xml(string name, string ssid, WifiSecurity security, string password, bool automatic)
    {
        var (authentication, encryption) = security switch
        {
            WifiSecurity.EnhancedOpen => ("OWE", "AES"),
            WifiSecurity.Wpa2 => ("WPA2PSK", "AES"),
            WifiSecurity.Wpa3 => ("WPA3SAE", "AES"),
            _ => ("open", "none"),
        };
        string key = NeedsPassword(security)
            ? $"<sharedKey><keyType>{(security == WifiSecurity.Wpa2 && IsRawKey(password) ? "networkKey" : "passPhrase")}</keyType><protected>false</protected><keyMaterial>{SecurityElement.Escape(password)}</keyMaterial></sharedKey>"
            : "";
        return "<?xml version=\"1.0\"?><WLANProfile xmlns=\"http://www.microsoft.com/networking/WLAN/profile/v1\">"
            + $"<name>{SecurityElement.Escape(name)}</name><SSIDConfig><SSID><hex>{ssid}</hex></SSID></SSIDConfig>"
            + $"<connectionType>ESS</connectionType><connectionMode>{(automatic ? "auto" : "manual")}</connectionMode>"
            + $"<MSM><security><authEncryption><authentication>{authentication}</authentication><encryption>{encryption}</encryption>"
            + $"<useOneX>false</useOneX></authEncryption>{key}</security></MSM></WLANProfile>";
    }
}
