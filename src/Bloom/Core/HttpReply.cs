using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Bloom.Core;

/// A small text reply. Stop at the headers for a refusal; otherwise the same deadline includes the body,
/// even without Content-Length. ReadAsStringAsync honours the declared charset and the byte order mark.
internal static class HttpReply
{
    public static async Task<(HttpStatusCode Status, string? Text)> ReadAsync(HttpClient client, HttpRequestMessage request, int maxBytes, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(client.Timeout);
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) return (response.StatusCode, null);
        await response.Content.LoadIntoBufferAsync(maxBytes, limit.Token).ConfigureAwait(false);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(limit.Token).ConfigureAwait(false));
    }
}
