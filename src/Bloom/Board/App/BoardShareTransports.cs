using System;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Board.Host;

namespace Bloom.Board.App;

/// How a share reaches its guests.
internal enum BoardShareTransport
{
    /// Only this PC (http://127.0.0.1): a test, or a guest on the same machine.
    LocalOnly,

    /// A Cloudflare quick tunnel (cloudflared, fetched on first use, its signature checked before every start).
    CloudflareTunnel,

    /// Tailscale Serve on the user's own tailnet (port 8443, the user's own :443 rules left alone).
    TailscaleServe,
}

/// What makes the share's loopback server reachable, and takes it down again.
internal interface IBoardShareTransport : IAsyncDisposable
{
    /// The public origin (https, or http on this PC) that forwards to `localPort`.
    Task<Uri> StartAsync(int localPort, CancellationToken ct);

    Task StopAsync(CancellationToken ct);
}

internal static class BoardShareTransports
{
    public static IBoardShareTransport Create(BoardShareTransport kind) => kind switch
    {
        BoardShareTransport.LocalOnly => new LocalOnlyTransport(),
        BoardShareTransport.CloudflareTunnel => new CloudflareShareTransport(),
        BoardShareTransport.TailscaleServe => new TailscaleShareTransport(),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "not a share transport"),
    };
}

internal sealed class LocalOnlyTransport : IBoardShareTransport
{
    public Task<Uri> StartAsync(int localPort, CancellationToken ct) => Task.FromResult(new Uri("http://127.0.0.1:" + localPort));

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

internal sealed class CloudflareShareTransport : IBoardShareTransport
{
    private readonly TunnelRunner runner = new();

    public async Task<Uri> StartAsync(int localPort, CancellationToken ct)
    {
        await runner.EnsureCloudflaredAsync(null, ct).ConfigureAwait(false);
        return await runner.StartQuickTunnelAsync(localPort, null, ct).ConfigureAwait(false);
    }

    public Task StopAsync(CancellationToken ct)
    {
        runner.Stop();
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync() => runner.DisposeAsync();
}

internal sealed class TailscaleShareTransport : IBoardShareTransport
{
    private int servedPort;
    internal Func<int, CancellationToken, Task<Uri?>> StartServe { get; init; } = static (port, ct) => TailscaleHelper.StartServeAsync(port, ct);
    internal Func<int, CancellationToken, Task<bool>> StopServe { get; init; } = static (port, ct) => TailscaleHelper.StopServeAsync(port, ct);

    public async Task<Uri> StartAsync(int localPort, CancellationToken ct)
    {
        var url = await StartServe(localPort, ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Tailscale Serve did not start (Tailscale missing, signed out or refused).");
        servedPort = localPort;
        return url;
    }

    public async Task StopAsync(CancellationToken ct)
    {
        int port = Interlocked.Exchange(ref servedPort, 0);
        // Another owner may have taken the port by the time DisposeAsync runs. Report, never retry.
        if (port > 0 && !await StopServe(port, ct).ConfigureAwait(false))
            throw new InvalidOperationException("Tailscale Serve did not confirm route removal.");
    }

    public async ValueTask DisposeAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await StopAsync(limit.Token).ConfigureAwait(false);
    }
}
