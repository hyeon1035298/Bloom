using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bloom.WinKey;

namespace Bloom.App;

/// Per-user portable installs. The release is verified before extraction or promotion. The staging folder is
/// on the destination volume, so another run can see the complete package or no package, never a partial one.
internal static class SetupDownload
{
    internal const long MaxBytes = 600L * 1024 * 1024;
    private const int MaxManifest = 1024 * 1024;

    /// How long an attempt may go without a further hundredth of the download: a slow line may take hours for all of it.
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(20);

    /// A virus scanner may hold a new file for a moment, and the folder it is in can't be moved meanwhile.
    private const int MoveTries = 10;
    private static readonly TimeSpan MoveWait = TimeSpan.FromMilliseconds(500);

    public static async Task<string> InstallAsync(string kind, string root, IProgress<(string step, double? fraction)> progress,
        CancellationToken ct, HttpMessageHandler? handler = null)
    {
        bool arm = Platform(RuntimeInformation.OSArchitecture, Environment.OSVersion.Version);
        string target = Path.Combine(root, kind);
        string exe = SetupPaths.Executable(root, kind);
        // A file that arrived since detection was not our verified download. Never run or replace it here.
        if (File.Exists(exe)) throw new SetupError(SetupError.Check);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(Limit);
        var token = timeout.Token;
        using var http = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Bloom-Setup");
        progress.Report((Tr("버전 확인 중", "Checking the release"), null));
        SetupPackage release = await Resolve(http, kind, arm, token);
        if (release.Size is <= 0 or > MaxBytes) throw new InvalidDataException();
        RemoveLeft(root, kind);
        string staging = Path.Combine(root, StagingName(kind) + Guid.NewGuid().ToString("N"));
        string contents = Path.Combine(staging, "tool");
        string file = kind == "chatgpt" ? Path.Combine(staging, "package.tar.gz") : Path.Combine(contents, Path.GetFileName(exe));
        try
        {
            Directory.CreateDirectory(contents);
            using var response = await Download(http, release, token);
            await Save(response.Content, file, release, progress, () => timeout.CancelAfter(Limit), token);
            progress.Report((Tr("설치 파일 확인 중", "Verifying the download"), null));
            await using (var stream = File.OpenRead(file))
            {
                string hash = Convert.ToHexString(await SHA256.HashDataAsync(stream, token));
                if (!string.Equals(hash, release.Digest, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException();
                if (kind == "claude" && EverythingSetup.SignedBy(file, fetch: true) != "Anthropic, PBC") throw new InvalidDataException();
                if (kind == "chatgpt")
                {
                    progress.Report((Tr("설치 파일 압축 푸는 중", "Unpacking the download"), null));
                    stream.Position = 0;
                    await CodexPackage.UnpackAsync(stream, contents, token);
                }
            }
            token.ThrowIfCancellationRequested();
            // What is left of a tool whose program was deleted or quarantined makes room, and goes with the staging folder.
            if (Directory.Exists(target) && !File.Exists(exe)) await Move(target, Path.Combine(staging, "old"), token);
            await Move(contents, target, token); // never replace a tool that arrived while the download ran
            return exe;
        }
        finally
        {
            Remove(staging);
        }
    }

    private static async Task Move(string from, string to, CancellationToken ct)
    {
        for (int tries = 1; ; tries++)
        {
            try
            {
                Directory.Move(from, to);
                return;
            }
            catch (Exception e) when (tries < MoveTries && !Directory.Exists(to) && e is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(MoveWait, ct);
            }
        }
    }

    /// The staging folders of a tool whose installation ended with Bloom. Another tool may be on its way in one of its own.
    private static void RemoveLeft(string root, string kind)
    {
        if (!Directory.Exists(root)) return;
        foreach (string left in Directory.GetDirectories(root, StagingName(kind) + "*")) Remove(left);
    }

    private static string StagingName(string kind) => $".{kind}-";

    private static void Remove(string staging)
    {
        try { if (Directory.Exists(staging)) Directory.Delete(staging, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Core.Log.Error("setup staging", e);
        }
    }

    internal static bool Platform(Architecture architecture, Version windows)
    {
        if (windows < new Version(10, 0, 17763) || architecture is not (Architecture.X64 or Architecture.Arm64))
            throw new SetupError(SetupError.System);
        return architecture == Architecture.Arm64;
    }

    private static async Task<SetupPackage> Resolve(HttpClient http, string kind, bool arm, CancellationToken ct)
    {
        try
        {
            if (kind == "claude")
            {
                string version = SetupPackage.Stable((await Text(http, SetupPackage.Claude + "/latest", ct)).Trim(), "");
                using var manifest = JsonDocument.Parse(await Text(http, $"{SetupPackage.Claude}/{version}/manifest.json", ct));
                return SetupPackage.Anthropic(manifest.RootElement, version, arm);
            }
            bool codex = kind == "chatgpt";
            if (codex)
            {
                try
                {
                    using var release = JsonDocument.Parse(await Text(http, SetupPackage.Codex + "/channels/latest", ct));
                    return SetupPackage.ReleaseAsset(release.RootElement, true, arm, github: false);
                }
                catch (HttpRequestException e) when (Unavailable(e)) { /* The same release is on GitHub. */ }
            }
            string url = SetupPackage.Release(codex ? SetupPackage.OpenAiRepo : SetupPackage.OmpRepo);
            using var metadata = JsonDocument.Parse(await Text(http, url, ct));
            return SetupPackage.ReleaseAsset(metadata.RootElement, codex, arm, github: true);
        }
        catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new InvalidDataException(null, e);
        }
    }

    private static async Task<string> Text(HttpClient http, string url, CancellationToken ct)
    {
        using var response = await Get(http, new Uri(url), ct);
        if (response.Content.Headers.ContentLength > MaxManifest) throw new InvalidDataException();
        await response.Content.LoadIntoBufferAsync(MaxManifest, ct);
        return await response.Content.ReadAsStringAsync(ct);
    }

    // Use a mirror for an unavailable host or asset, not to sidestep a proxy, TLS or access denial.
    private static bool Unavailable(HttpRequestException e) =>
        e.HttpRequestError is HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError ||
        e.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;

    private static async Task<HttpResponseMessage> Download(HttpClient http, SetupPackage package, CancellationToken ct)
    {
        try { return await Get(http, new Uri(package.Url), ct); }
        catch (HttpRequestException e) when (package.Mirror is not null && Unavailable(e))
        {
            return await Get(http, new Uri(package.Mirror), ct);
        }
    }

    private static async Task<HttpResponseMessage> Get(HttpClient http, Uri uri, CancellationToken ct)
    {
        var response = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
        if (response.IsSuccessStatusCode) return response;
        using (response)
        {
            if ((int)response.StatusCode is >= 300 and < 400)
            {
                // Only GitHub uses a redirect, once, to its signed asset URL.
                if (uri.Host != "github.com" || response.Headers.Location is not { IsAbsoluteUri: true } next
                    || next.Scheme != Uri.UriSchemeHttps || !next.IsDefaultPort || next.UserInfo.Length != 0
                    || next.Host != "release-assets.githubusercontent.com" || !next.AbsolutePath.StartsWith("/github-production-release-asset/", StringComparison.Ordinal))
                    throw new InvalidDataException();
                return await Get(http, next, ct);
            }
            throw new HttpRequestException(null, null, response.StatusCode);
        }
    }

    private static async Task Save(HttpContent content, string file, SetupPackage package,
        IProgress<(string step, double? fraction)> progress, Action moved, CancellationToken ct)
    {
        long? size = content.Headers.ContentLength ?? package.Size;
        if (size is > MaxBytes or <= 0 || package.Size is not null && size != package.Size) throw new InvalidDataException();
        string step = Tr("다운로드 중", "Downloading");
        progress.Report((step, size.HasValue ? 0 : null));
        await using var input = await content.ReadAsStreamAsync(ct);
        await using var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
        byte[] buffer = new byte[81920];
        long total = 0;
        int last = 0, n;
        while ((n = await input.ReadAsync(buffer, ct)) > 0)
        {
            total += n;
            if (total > MaxBytes || total > size) throw new InvalidDataException();
            await output.WriteAsync(buffer.AsMemory(0, n), ct);
            if (size is long length && (int)(total * 100 / length) > last)
            {
                last = (int)(total * 100 / length);
                moved();
                progress.Report((step, last / 100.0));
            }
        }
        if (total == 0 || size.HasValue && total != size) throw new InvalidDataException();
    }
}
