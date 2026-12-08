using System;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.Ocr.GoogleLens;

/// The key Lens's address wants with each call (X-Goog-Api-Key): the one Chrome's Lens overlay sends. It is not kept in
/// Bloom's code: the first Lens call of a run reads it from chrome-lens-py's source on GitHub (MIT), which follows Chrome
/// when the key changes, and the run keeps it. A key the address refuses is read again before the next call.
internal static partial class LensKey
{
    /// The file of chrome-lens-py that names the key (`DEFAULT_API_KEY = "…"`).
    public const string Source = "https://raw.githubusercontent.com/bropines/chrome-lens-py/main/src/chrome_lens_py/constants.py";

    /// Reading the source ends after this long.
    private static readonly TimeSpan ReadLimit = TimeSpan.FromSeconds(10);

    /// After a failed reading the source is not asked again for this long: every live reading would ask it otherwise.
    private static readonly TimeSpan Rest = TimeSpan.FromMinutes(1);

    private static readonly SemaphoreSlim Turn = new(1, 1);
    private static string? key;
    private static long failedAt = -1, readAt; // Environment.TickCount64 values; -1 never failed

    /// The key, read from Source the first time. Throws LensException when it can't be had.
    public static async Task<string> Get(HttpClient http, CancellationToken ct)
    {
        if (Volatile.Read(ref key) is { } known) return known;
        await Turn.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (key is { } read) return read;
            if (failedAt >= 0 && Environment.TickCount64 - failedAt < (long)Rest.TotalMilliseconds) throw new LensException("no key: the last reading of it failed");
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(ReadLimit);
            string text;
            try
            {
                text = await http.GetStringAsync(Source, limit.Token).ConfigureAwait(false);
            }
            catch (Exception e) when (e is HttpRequestException || e is OperationCanceledException && !ct.IsCancellationRequested)
            {
                failedAt = Environment.TickCount64;
                throw new LensException("no key: " + e.Message, e);
            }
            if (Parse(text) is not { } found)
            {
                failedAt = Environment.TickCount64;
                throw new LensException("no key in " + Source);
            }
            Log.Write("lens: key read from chrome-lens-py");
            Interlocked.Exchange(ref readAt, Environment.TickCount64);
            Volatile.Write(ref key, found);
            return found;
        }
        finally
        {
            Turn.Release();
        }
    }

    /// The address refused the key (it changed): read again before the next call, unless it was read within Rest (the
    /// refusal is then about something else, and the source is not asked at every call).
    public static void Refused(string was)
    {
        if (Environment.TickCount64 - Interlocked.Read(ref readAt) >= (long)Rest.TotalMilliseconds) Interlocked.CompareExchange(ref key, null, was);
    }

    /// The key named in chrome-lens-py's constants file, or null when it names none of a Google key's shape.
    internal static string? Parse(string text) => KeyLine().Match(text) is { Success: true } m ? m.Groups[1].Value : null;

    [GeneratedRegex("""^\s*DEFAULT_API_KEY\s*=\s*["'](AIza[0-9A-Za-z_\-]{35})["']""", RegexOptions.Multiline)]
    private static partial Regex KeyLine();
}
