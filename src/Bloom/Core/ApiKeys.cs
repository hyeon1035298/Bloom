using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace Bloom.Core;

/// The API keys the user entered in 설정 > AI 계정, one per provider: kept only on this PC, in the data folder, each
/// encrypted for this Windows user (DPAPI, CurrentUser) so the file alone opens nowhere else. A key is read back only
/// to make a request to its own provider; it is never logged, shown, exported or sent anywhere else.
internal static class ApiKeys
{
    /// Mixed into the encryption so another program's DPAPI blob can't be passed off as Bloom's (not a secret).
    private static readonly byte[] Entropy = "Bloom.ApiKeys.v1"u8.ToArray();

    private const string FileName = "api-keys.json";

    private static readonly object Gate = new();
    private static Dictionary<string, string>? blobs; // provider id → base64 DPAPI blob, as in the file

    private static string FilePath => Paths.In(FileName);

    /// A key is stored for the provider (the recording mode shows none).
    public static bool Has(string provider)
    {
        if (Demo.On) return false;
        lock (Gate) return Blobs().ContainsKey(provider);
    }

    /// The provider's key in clear, for its request only; null when none is stored or it no longer opens (another
    /// Windows user, a copied file).
    public static string? Get(string provider)
    {
        if (Demo.On) return null;
        string? blob;
        lock (Gate)
        {
            if (!Blobs().TryGetValue(provider, out blob)) return null;
        }
        return Unprotect(blob);
    }

    /// Encrypts and stores the key. The DPAPI call and the file write happen outside Gate (the UI takes it to ask Has),
    /// the writes one at a time, each with the latest keys.
    public static void Set(string provider, string key)
    {
        string blob = Protect(key.Trim());
        ReadAgainIfBlocked();
        lock (Gate) Blobs()[provider] = blob;
        Persist();
    }

    public static void Remove(string provider)
    {
        ReadAgainIfBlocked();
        bool removed;
        lock (Gate) removed = Blobs().Remove(provider);
        if (removed) Persist();
    }

    /// The file did not read when it was loaded, so nothing was written over it: before a change it is read again, and
    /// once it reads, the change is written with the keys in it (what was set meanwhile laid over them). While it still
    /// can't be read, the keys stay for this run only. Off the UI thread: the read may wait for another program.
    private static void ReadAgainIfBlocked()
    {
        if (!Json.IsBlocked(FilePath)) return;
        var onDisk = Read(FilePath);
        if (Json.IsBlocked(FilePath)) return;
        lock (Gate)
        {
            if (blobs is not null)
                foreach (var (provider, blob) in blobs) onDisk[provider] = blob;
            blobs = onDisk;
        }
    }

    /// Set and Remove on a worker thread, for the UI (설정 > AI 계정).
    public static Task SetAsync(string provider, string key) => Task.Run(() => Set(provider, key));

    public static Task RemoveAsync(string provider) => Task.Run(() => Remove(provider));

    private static readonly object WriteGate = new();

    private static void Persist()
    {
        lock (WriteGate)
        {
            Dictionary<string, string> now;
            lock (Gate) now = new(Blobs());
            Write(FilePath, now);
        }
    }

    private static Dictionary<string, string> Blobs() => blobs ??= Read(FilePath);

    /// The caller keeps the string, but the UTF-8 copy is only needed for the DPAPI call.
    internal static string Protect(string key)
    {
        byte[] clear = Encoding.UTF8.GetBytes(key);
        try
        {
            return Convert.ToBase64String(ProtectedData.Protect(clear, Entropy, DataProtectionScope.CurrentUser));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(clear);
        }
    }

    internal static string? Unprotect(string blob)
    {
        byte[]? clear = null;
        try
        {
            clear = ProtectedData.Unprotect(Convert.FromBase64String(blob), Entropy, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(clear);
        }
        catch (Exception e) when (e is CryptographicException or FormatException)
        {
            Log.Write("api keys: a stored key could not be opened"); // never the blob or the key
            return null;
        }
        finally
        {
            if (clear is not null) CryptographicOperations.ZeroMemory(clear);
        }
    }

    /// Through Json.Load: a file that can't be read leaves no keys this run and is not written over (Write is refused
    /// until a later read works), so one Set can't wipe the others; a broken one is kept beside it as .broken.
    internal static Dictionary<string, string> Read(string file) => Json.Load<Dictionary<string, string>>(file);

    internal static void Write(string file, Dictionary<string, string> values) => Json.SaveText(file, JsonSerializer.Serialize(values));
}
