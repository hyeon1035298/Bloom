namespace Bloom.Native;

internal enum WifiSecurity
{
    Open,
    /// Encrypted, without a password (OWE).
    EnhancedOpen,
    Wpa2,
    Wpa3,
    /// A company's sign-in, or the old WEP and WPA.
    Other,
}
