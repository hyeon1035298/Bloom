using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Core;

namespace Bloom.Ocr.GoogleLens;

/// 번역 방식 'Google 렌즈': the area's picture sent where Chrome's Lens overlay sends it, read and translated there in
/// one call. Google offers no public interface for this; it is the address, key (LensKey) and headers Chrome uses, as
/// chrome-lens-py (MIT) sends them, so it can stop working or be refused at any time (the user is told so once, before
/// the first use). No login, no cookie: the picture and the languages are all that is sent. When this breaks, the
/// constants here are the one place to change.
internal static class LensClient
{
    public const string Address = "https://lensfrontend-pa.googleapis.com/v1/crupload";

    /// Chrome on Windows, as the requests the address expects come from.
    private const string Agent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36";

    /// Chrome's picture: JPEG at quality 40, made smaller only when it is both larger than MaxArea pixels and wider or
    /// taller than MaxSide (Chromium's lens::ShouldDownscaleSize).
    private const int Quality = 40, MaxArea = 1_500_000, MaxSide = 1600;

    /// Refusals for load (429) and the server's passing errors are tried again this many times, waiting 1 s, then 2 s
    /// (or what Retry-After says, up to MaxWait).
    private const int Retries = 2;

    private static readonly TimeSpan FirstWait = TimeSpan.FromSeconds(1), MaxWait = TimeSpan.FromSeconds(30);

    /// One call, from sending to the whole answer, ends after this long.
    private static readonly TimeSpan CallLimit = TimeSpan.FromSeconds(20);

    private static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        ConnectTimeout = TimeSpan.FromSeconds(10),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
        AllowAutoRedirect = false,
    })
    { Timeout = Timeout.InfiniteTimeSpan };

    /// QA: another address in place of Address, to see a refusal fall back to AI. Null in a real run.
    internal static string? AddressForQa;

    /// The area's pixels (`bgra`, `width` × `height`, at least that long) read and translated: `reading` the language to
    /// read in ("" = Lens detects it), `source` the language to translate from ("auto" = detected), `target` into.
    /// Throws LensException when Lens can't be used for it; OperationCanceledException when `ct` is cancelled.
    public static async Task<LensReading> Read(byte[] bgra, int width, int height, string reading, string source, string target, CancellationToken ct)
    {
        var (jpeg, w, h) = await Task.Run(() => Jpeg(bgra, width, height), ct).ConfigureAwait(false);
        var uuid = unchecked((ulong)Random.Shared.NextInt64(long.MaxValue));
        var body = LensRequest.Make(jpeg, w, h, reading, source, target, uuid, (ulong)(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 1000));
        var watch = Stopwatch.StartNew();
        byte[] answer = await Send(body, ct).ConfigureAwait(false);
        var r = LensResponse.Parse(answer, w, h);
        Log.Write($"lens: {w}x{h}, {jpeg.Length / 1024} KB up, {answer.Length / 1024} KB back, {r.Paragraphs.Count} paragraphs, language {r.Language}, {watch.ElapsedMilliseconds} ms");
        return r;
    }

    /// A Bloom language tag (OcrLanguages) as Lens names it: Chinese is the simplified one, as Bloom translates into.
    public static string Code(string tag) => tag == "zh" ? "zh-CN" : tag;

    private static async Task<byte[]> Send(byte[] body, CancellationToken ct)
    {
        string key = await LensKey.Get(Http, ct).ConfigureAwait(false);
        for (int attempt = 0; ; attempt++)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(CallLimit);
            using var request = new HttpRequestMessage(HttpMethod.Post, AddressForQa ?? Address) { Content = new ByteArrayContent(body) };
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/x-protobuf");
            request.Headers.TryAddWithoutValidation("User-Agent", Agent);
            request.Headers.TryAddWithoutValidation("Accept", "*/*");
            request.Headers.TryAddWithoutValidation("X-Goog-Api-Key", key);
            HttpResponseMessage response;
            try
            {
                response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
            }
            catch (HttpRequestException e)
            {
                throw new LensException("no connection: " + e.Message, e);
            }
            catch (OperationCanceledException e) when (!ct.IsCancellationRequested)
            {
                throw new LensException("no answer in time", e);
            }
            using (response)
            {
                int code = (int)response.StatusCode;
                if (response.IsSuccessStatusCode)
                {
                    try
                    {
                        return await response.Content.ReadAsByteArrayAsync(limit.Token).ConfigureAwait(false);
                    }
                    catch (Exception e) when (e is HttpRequestException or IOException || e is OperationCanceledException && !ct.IsCancellationRequested)
                    {
                        throw new LensException("answer cut short", e);
                    }
                }
                // a key it no longer takes (400 "API key not valid", 401, 403): read it again for the next call
                if (code is 400 or 401 or 403) LensKey.Refused(key);
                if (attempt >= Retries || code is not (429 or 500 or 502 or 503 or 504)) throw new LensException("refused: HTTP " + code);
                var wait = response.Headers.RetryAfter?.Delta ?? FirstWait * Math.Pow(2, attempt);
                Log.Write($"lens: HTTP {code}, again in {wait.TotalSeconds:0.#} s");
                await Task.Delay(wait < MaxWait ? wait : MaxWait, ct).ConfigureAwait(false);
            }
        }
    }

    /// The picture as it is sent, and its size.
    private static (byte[] jpeg, int width, int height) Jpeg(byte[] bgra, int width, int height)
    {
        BitmapSource frame = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, bgra, width * 4);
        if ((long)width * height > MaxArea && (width > MaxSide || height > MaxSide))
        {
            double s = Math.Min((double)MaxSide / width, (double)MaxSide / height);
            frame = new TransformedBitmap(frame, new ScaleTransform(s, s));
        }
        var encoder = new JpegBitmapEncoder { QualityLevel = Quality };
        encoder.Frames.Add(BitmapFrame.Create(frame));
        using var bytes = new MemoryStream();
        encoder.Save(bytes);
        return (bytes.ToArray(), frame.PixelWidth, frame.PixelHeight);
    }
}
