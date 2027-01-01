using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Ai;
using Bloom.Core;
using Bloom.WinKey;

namespace Bloom.Board.Host;

/// The share's way out: cloudflared's Quick Tunnel (no account, a random https://*.trycloudflare.com address). The
/// cloudflared exe is fetched once from Cloudflare's official GitHub release, only when missing, and kept only when its
/// SHA-256 matches the one the release publishes. Every start checks Cloudflare's signature on the file first: it stays
/// in the user's own folder, where any of their programs could have changed it since. The tunnel process runs in a
/// kill-on-close job, so it ends with this object, with Stop, or with the host process however that ends.
internal sealed class TunnelRunner : IAsyncDisposable
{
    public const string AssetName = "cloudflared-windows-amd64.exe";
    public const string ReleaseApi = "https://api.github.com/repos/cloudflare/cloudflared/releases/latest";
    public const string DownloadPrefix = "https://github.com/cloudflare/cloudflared/releases/download/";
    public const long MaxDownloadBytes = 200L * 1024 * 1024;

    /// The Authenticode signer (the certificate's simple name) of cloudflared's Windows releases.
    public const string Signer = "Cloudflare, Inc.";

    private static readonly TimeSpan DefaultStartTimeout = TimeSpan.FromSeconds(45);

    private readonly string? exePath;
    private readonly HttpMessageHandler? handler;
    private readonly object gate = new();
    private Process? process;
    private CommandJob? job;
    private bool starting;
    private bool disposed;

    /// `cloudflaredPath` (default: tools\cloudflared.exe under Bloom's local folder) and `handler` (default: the
    /// network) are for tests.
    public TunnelRunner(string? cloudflaredPath = null, HttpMessageHandler? handler = null)
    {
        exePath = cloudflaredPath;
        this.handler = handler;
    }

    public string CloudflaredPath => exePath ?? Paths.InLocal(Path.Combine("tools", "cloudflared.exe"));

    /// The tunnel's public address once StartQuickTunnelAsync gave it.
    public Uri? PublicUrl { get; private set; }

    public bool Running
    {
        get
        {
            lock (gate)
                return process is { HasExited: false };
        }
    }

    /// cloudflared.exe, downloaded and checked against its release first when it is not there yet. One that is there is
    /// returned as it is: StartQuickTunnelAsync checks it right before running it.
    public async Task<string> EnsureCloudflaredAsync(IProgress<long>? progress, CancellationToken ct)
    {
        string path = CloudflaredPath;
        if (File.Exists(path)) return path;
        using var http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        http.Timeout = TimeSpan.FromMinutes(10);
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Bloom-Board");

        var (url, sha) = await ReleaseAssetAsync(http, ct).ConfigureAwait(false);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string partial = path + "." + Guid.NewGuid().ToString("N") + ".download";
        try
        {
            string got;
            using (var response = await http.GetAsync(new Uri(url), HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                if (response.Content.Headers.ContentLength > MaxDownloadBytes) throw new InvalidDataException("cloudflared download is larger than expected.");
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var body = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                await using (body.ConfigureAwait(false))
                {
                    var file = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None);
                    await using (file.ConfigureAwait(false))
                    {
                        var buffer = new byte[81920];
                        long total = 0;
                        int n;
                        while ((n = await body.ReadAsync(buffer.AsMemory(), ct).ConfigureAwait(false)) > 0)
                        {
                            total += n;
                            if (total > MaxDownloadBytes) throw new InvalidDataException("cloudflared download is larger than expected.");
                            hash.AppendData(buffer, 0, n);
                            await file.WriteAsync(buffer.AsMemory(0, n), ct).ConfigureAwait(false);
                            progress?.Report(total);
                        }
                    }
                }
                got = Convert.ToHexStringLower(hash.GetHashAndReset());
            }
            if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(got), Encoding.ASCII.GetBytes(sha)))
                throw new InvalidDataException("cloudflared's SHA-256 does not match its release.");
            File.Move(partial, path, overwrite: true);
            return path;
        }
        finally
        {
            try
            {
                if (File.Exists(partial)) File.Delete(partial);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // left for the next try, which overwrites it
            }
        }
    }

    /// Removes the kept cloudflared.exe, so the next EnsureCloudflaredAsync downloads it again.
    public void Discard() => File.Delete(CloudflaredPath);

    /// `file` carries Cloudflare's valid signature. Needs no network once Windows has the chain's certificates.
    internal static bool IsCloudflares(string file) =>
        (EverythingSetup.SignedBy(file) ?? EverythingSetup.SignedBy(file, fetch: true)) == Signer;

    /// The release's download address of AssetName and its SHA-256 (lowercase hex).
    private static async Task<(string Url, string Sha256)> ReleaseAssetAsync(HttpClient http, CancellationToken ct)
    {
        using var response = await http.GetAsync(new Uri(ReleaseApi), ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        string json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        return ParseRelease(json) ?? throw new InvalidDataException("The cloudflared release names no checked " + AssetName + ".");
    }

    /// From GitHub's release JSON: AssetName's download address (only Cloudflare's own release downloads) and its SHA-256,
    /// from the asset's `digest` or, for releases from before GitHub kept digests, the checksum list in the release notes.
    internal static (string Url, string Sha256)? ParseRelease(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
            foreach (var asset in assets.EnumerateArray())
            {
                if (!asset.TryGetProperty("name", out var name) || name.GetString() != AssetName) continue;
                string? url = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
                if (url is null || !url.StartsWith(DownloadPrefix, StringComparison.Ordinal) || !url.EndsWith("/" + AssetName, StringComparison.Ordinal)) return null;
                string? sha = null;
                if (asset.TryGetProperty("digest", out var digest) && digest.GetString() is { } d && d.StartsWith("sha256:", StringComparison.Ordinal))
                    sha = d["sha256:".Length..].ToLowerInvariant();
                if (sha is null && root.TryGetProperty("body", out var body) && body.GetString() is { } notes) sha = ChecksumFromNotes(notes, AssetName);
                return sha is not null && ChunkedBlob.IsValidSha256(sha) ? (url, sha) : null;
            }
        }
        catch (JsonException)
        {
            return null;
        }
        return null;
    }

    /// "cloudflared-windows-amd64.exe: <64 hex>" (or the hash first) from a release's notes; requires exact token boundary.
    internal static string? ChecksumFromNotes(string notes, string asset)
    {
        foreach (string raw in notes.Split('\n'))
        {
            string line = raw.Trim();
            string[] tokens = line.Split([' ', ':', '\t', '|', '`', '*'], StringSplitOptions.RemoveEmptyEntries);
            bool hasAsset = false;
            string? foundHash = null;
            foreach (string token in tokens)
            {
                if (string.Equals(token, asset, StringComparison.Ordinal)) hasAsset = true;
                else if (foundHash is null && ChunkedBlob.IsValidSha256(token.ToLowerInvariant())) foundHash = token.ToLowerInvariant();
            }
            if (hasAsset && foundHash is not null) return foundHash;
        }
        return null;
    }

    /// Starts `cloudflared tunnel --url http://127.0.0.1:<port>` and gives its public https address once it prints it.
    /// Throws CloudflaredSignatureException, with nothing run, when the file is not Cloudflare's.
    public async Task<Uri> StartQuickTunnelAsync(int localPort, TimeSpan? timeout, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(localPort, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(localPort, 65535);
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (starting || process is { HasExited: false }) throw new InvalidOperationException("The tunnel runs already.");
            starting = true;
        }

        string exe = CloudflaredPath;
        if (!File.Exists(exe))
        {
            lock (gate) starting = false;
            throw new FileNotFoundException("cloudflared is not installed.", exe);
        }

        var info = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (string a in new[] { "tunnel", "--no-autoupdate", "--url", $"http://127.0.0.1:{localPort}", "--output", "json" }) info.ArgumentList.Add(a);

        var found = new TaskCompletionSource<Uri>(TaskCreationOptions.RunContinuationsAsynchronously);
        var p = new Process { StartInfo = info, EnableRaisingEvents = true };
        void Line(object sender, DataReceivedEventArgs e)
        {
            if (e.Data is { } line && TryParseTunnelUrl(line, out var url)) found.TrySetResult(url);
        }
        p.OutputDataReceived += Line;
        p.ErrorDataReceived += Line;
        p.Exited += (_, _) => found.TrySetException(new IOException("cloudflared ended before the tunnel was up."));
        try
        {
            await Task.Run(() =>
            {
                // held so that nothing can write to, replace or remove the file between its check and its start
                using var held = new FileStream(exe, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (!IsCloudflares(exe)) throw new CloudflaredSignatureException(exe);
                ct.ThrowIfCancellationRequested();
                if (!ChildProcess.Launching(p.Start)) throw new IOException("cloudflared did not start.");
            }, ct).ConfigureAwait(false);
        }
        catch
        {
            lock (gate) starting = false;
            p.Dispose();
            throw;
        }

        var newJob = CommandJob.Create();
        if (newJob is not null && !newJob.Add(p.Handle)) Log.Write("[board-host] cloudflared not in its job");
        bool abortMidStart = false;
        lock (gate)
        {
            starting = false;
            if (disposed) abortMidStart = true;
            else
            {
                process = p;
                job = newJob;
            }
        }
        if (abortMidStart)
        {
            KillProcessAndJob(p, newJob);
            throw new ObjectDisposedException(nameof(TunnelRunner));
        }

        p.BeginOutputReadLine();
        p.BeginErrorReadLine();

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(timeout ?? DefaultStartTimeout);
        try
        {
            Uri url;
            using (limit.Token.Register(() => found.TrySetCanceled(limit.Token)))
                url = await found.Task.ConfigureAwait(false);
            PublicUrl = url;
            return url;
        }
        catch
        {
            Stop();
            throw;
        }
    }

    /// The https://*.trycloudflare.com address in one line of cloudflared's log (JSON or plain); false for any other line,
    /// cloudflared's own API host included.
    internal static bool TryParseTunnelUrl(string line, [NotNullWhen(true)] out Uri? url)
    {
        url = null;
        if (line.Length > 8192) return false;
        string text = line;
        if (line.TrimStart().StartsWith('{'))
        {
            try
            {
                using var doc = JsonDocument.Parse(line);
                var sb = new StringBuilder();
                foreach (var property in doc.RootElement.EnumerateObject())
                    if (property.Value.ValueKind == JsonValueKind.String) sb.Append(property.Value.GetString()).Append(' ');
                text = sb.ToString();
            }
            catch (JsonException)
            {
                // read as plain text
            }
        }
        int at = 0;
        while ((at = text.IndexOf("https://", at, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            int end = at + "https://".Length;
            while (end < text.Length && (char.IsAsciiLetterOrDigit(text[end]) || text[end] is '-' or '.')) end++;
            string host = text[(at + "https://".Length)..end].TrimEnd('.').ToLowerInvariant();
            at = end;
            if (!host.EndsWith(".trycloudflare.com", StringComparison.Ordinal) || host == "api.trycloudflare.com") continue;
            string label = host[..^".trycloudflare.com".Length];
            if (label.Length == 0 || label.Contains('.', StringComparison.Ordinal)) continue;
            if (Uri.TryCreate("https://" + host, UriKind.Absolute, out var parsed))
            {
                url = parsed;
                return true;
            }
        }
        return false;
    }

    /// Ends cloudflared (and anything it started) now.
    public void Stop()
    {
        Process? p;
        CommandJob? j;
        lock (gate)
        {
            p = process;
            j = job;
            process = null;
            job = null;
        }
        PublicUrl = null;
        KillProcessAndJob(p, j);
    }

    public ValueTask DisposeAsync()
    {
        lock (gate) disposed = true;
        Stop();
        return ValueTask.CompletedTask;
    }

    private static void KillProcessAndJob(Process? p, CommandJob? j)
    {
        if (j is not null)
        {
            j.Kill();
            j.Dispose();
        }
        if (p is null) return;
        try
        {
            if (!p.HasExited)
            {
                p.Kill(entireProcessTree: true);
                p.WaitForExit(3000);
            }
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            // ended meanwhile
        }
        p.Dispose();
    }

    /// Runs `exe args` without a shell or window and gives its exit code and output; killed after `timeout`.
    internal static async Task<(int ExitCode, string Output)> RunToEndAsync(string exe, IEnumerable<string> args, TimeSpan timeout, CancellationToken ct)
    {
        var info = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (string a in args) info.ArgumentList.Add(a);
        using var p = ChildProcess.Spawn(info) ?? throw new IOException(exe + " did not start.");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(timeout);
        var output = p.StandardOutput.ReadToEndAsync(limit.Token);
        var errors = p.StandardError.ReadToEndAsync(limit.Token);
        try
        {
            await p.WaitForExitAsync(limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try
            {
                p.Kill(entireProcessTree: true);
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // ended meanwhile
            }
            throw;
        }
        // A child can keep an inherited pipe open after the command itself has exited.
        string text = await output.WaitAsync(limit.Token).ConfigureAwait(false) + await errors.WaitAsync(limit.Token).ConfigureAwait(false);
        return (p.ExitCode, text);
    }
}
