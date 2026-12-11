using System;
using System.Buffers.Text;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;

namespace Bloom.Board.Host;

/// The shared board's end-to-end encryption: a 256-bit key that travels only in a link's `#k=` fragment, AES-256-GCM
/// envelopes `[1B version][12B nonce][16B tag][ciphertext]` bound to a label (AAD, e.g. "{boardId}:op") so one board's
/// ciphertext never opens as another board's or another channel's, and constant-time checks for role tokens and PINs.
internal static class BoardCrypto
{
    public const int KeyBytes = 32;
    public const int NonceBytes = 12;
    public const int TagBytes = 16;
    public const byte Version = 1;

    /// Bytes an envelope adds to its plaintext.
    public const int HeaderBytes = 1 + NonceBytes + TagBytes;

    private const int PinIterations = 100_000;

    /// A new board key from the OS CSPRNG.
    public static byte[] NewKey() => RandomNumberGenerator.GetBytes(KeyBytes);

    /// A new random token (role tokens, client ids), base64url without padding.
    public static string NewToken(int bytes = 24) => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(bytes));

    public static string EncodeKey(ReadOnlySpan<byte> key)
    {
        if (key.Length != KeyBytes) throw new ArgumentException("A board key is 32 bytes.", nameof(key));
        return Base64Url.EncodeToString(key);
    }

    /// The key a `#k=` value carries; false for anything that is not 32 bytes of base64url.
    public static bool TryDecodeKey(string? text, [NotNullWhen(true)] out byte[]? key)
    {
        key = null;
        if (string.IsNullOrEmpty(text) || text.Length > 64 || !Base64Url.IsValid(text.AsSpan())) return false;
        byte[] bytes;
        try
        {
            bytes = Base64Url.DecodeFromChars(text.AsSpan());
        }
        catch (FormatException)
        {
            return false;
        }
        if (bytes.Length != KeyBytes) return false;
        key = bytes;
        return true;
    }

    /// Encrypts `plain` under `key`, bound to `aad` (UTF-8; null binds nothing).
    public static byte[] Seal(ReadOnlySpan<byte> key, ReadOnlySpan<byte> plain, string? aad)
    {
        if (key.Length != KeyBytes) throw new ArgumentException("A board key is 32 bytes.", nameof(key));
        var envelope = new byte[HeaderBytes + plain.Length];
        envelope[0] = Version;
        var nonce = envelope.AsSpan(1, NonceBytes);
        RandomNumberGenerator.Fill(nonce);
        using var gcm = new AesGcm(key, TagBytes);
        gcm.Encrypt(nonce, plain, envelope.AsSpan(HeaderBytes), envelope.AsSpan(1 + NonceBytes, TagBytes), Aad(aad));
        return envelope;
    }

    /// The plaintext of `envelope`; false when the key, the label or a single byte is wrong.
    public static bool TryOpen(ReadOnlySpan<byte> key, ReadOnlySpan<byte> envelope, string? aad, [NotNullWhen(true)] out byte[]? plain)
    {
        plain = null;
        if (key.Length != KeyBytes || !IsEnvelope(envelope)) return false;
        var result = new byte[envelope.Length - HeaderBytes];
        try
        {
            using var gcm = new AesGcm(key, TagBytes);
            gcm.Decrypt(envelope.Slice(1, NonceBytes), envelope[HeaderBytes..], envelope.Slice(1 + NonceBytes, TagBytes), result, Aad(aad));
        }
        catch (CryptographicException)
        {
            CryptographicOperations.ZeroMemory(result);
            return false;
        }
        plain = result;
        return true;
    }

    /// TryOpen that throws CryptographicException when the envelope does not open.
    public static byte[] Open(ReadOnlySpan<byte> key, ReadOnlySpan<byte> envelope, string? aad) =>
        TryOpen(key, envelope, aad, out var plain) ? plain : throw new CryptographicException("The envelope does not open with this key and label.");

    /// The envelope's outer shape (version and length) without opening it: what a relay that holds no key can check.
    public static bool IsEnvelope(ReadOnlySpan<byte> envelope) => envelope.Length >= HeaderBytes && envelope[0] == Version;

    /// Two tokens compared in time that depends on neither (both hashed first, so their lengths don't show either).
    public static bool TokenEquals(string? a, string? b)
    {
        if (a is null || b is null) return false;
        Span<byte> ha = stackalloc byte[32];
        Span<byte> hb = stackalloc byte[32];
        SHA256.HashData(Encoding.UTF8.GetBytes(a), ha);
        SHA256.HashData(Encoding.UTF8.GetBytes(b), hb);
        return CryptographicOperations.FixedTimeEquals(ha, hb);
    }

    /// A PIN's salted PBKDF2-SHA256 hash; the PIN itself is never kept.
    public static byte[] HashPin(string pin, ReadOnlySpan<byte> salt) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(pin), salt, PinIterations, HashAlgorithmName.SHA256, 32);

    public static bool PinMatches(string? pin, ReadOnlySpan<byte> salt, ReadOnlySpan<byte> hash) =>
        pin is not null && CryptographicOperations.FixedTimeEquals(HashPin(pin, salt), hash);

    private static ReadOnlySpan<byte> Aad(string? aad) => aad is null ? default : Encoding.UTF8.GetBytes(aad);
}
