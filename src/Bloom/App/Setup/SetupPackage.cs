using System;
using System.IO;
using System.Text.Json;

namespace Bloom.App;

/// An exact release. Neither a URL nor a filename returned by a metadata service is used as a destination.
internal sealed record SetupPackage(string Version, string Url, string Digest, long? Size, string? Mirror = null)
{
    public const string Claude = "https://downloads.claude.ai/claude-code-releases";
    public const string Codex = "https://releases.openai.com/codex";
    public const string OpenAiRepo = "openai/codex", OmpRepo = "can1357/oh-my-pi";

    public static string Release(string repo) => $"https://api.github.com/repos/{repo}/releases/latest";

    public static string Stable(string tag, string prefix)
    {
        if (!tag.StartsWith(prefix, StringComparison.Ordinal)) throw new InvalidDataException();
        string v = tag[prefix.Length..];
        if (v.Length > 32 || !System.Version.TryParse(v, out var number) || number.Build < 0 || number.Revision >= 0 || v != number.ToString())
            throw new InvalidDataException();
        return v;
    }

    private static string Hash(string? hash) => hash is { Length: 64 } && Array.TrueForAll(hash.ToCharArray(), char.IsAsciiHexDigit)
        ? hash : throw new InvalidDataException();

    public static SetupPackage Anthropic(JsonElement release, string version, bool arm)
    {
        string platform = arm ? "win32-arm64" : "win32-x64";
        if (release.GetProperty("version").GetString() != version) throw new InvalidDataException();
        var asset = release.GetProperty("platforms").GetProperty(platform);
        if (asset.GetProperty("binary").GetString() != "claude.exe") throw new InvalidDataException();
        return new(version, $"{Claude}/{version}/{platform}/claude.exe", Hash(asset.GetProperty("checksum").GetString()), asset.GetProperty("size").GetInt64());
    }

    public static SetupPackage ReleaseAsset(JsonElement release, bool codex, bool arm, bool github)
    {
        string name = codex
            ? $"codex-package-{(arm ? "aarch64" : "x86_64")}-pc-windows-msvc.tar.gz"
            : $"omp-windows-{(arm ? "arm64" : "x64")}.exe";
        string tag = release.GetProperty("tag_name").GetString() ?? "";
        string version = Stable(tag, codex ? "rust-v" : "v");
        string repo = codex ? OpenAiRepo : OmpRepo;
        string alternate = $"https://github.com/{repo}/releases/download/{tag}/{name}";
        SetupPackage? package = null;
        foreach (var asset in release.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("name").GetString() != name) continue;
            if (package is not null || asset.GetProperty("digest").GetString() is not { } digest || !digest.StartsWith("sha256:", StringComparison.Ordinal))
                throw new InvalidDataException();
            long? size = asset.TryGetProperty("size", out var length) ? length.GetInt64() : null;
            package = github ? new(version, alternate, Hash(digest[7..]), size)
                : new(version, $"{Codex}/releases/{version}/{name}", Hash(digest[7..]), size, alternate);
        }
        return package ?? throw new InvalidDataException();
    }
}
