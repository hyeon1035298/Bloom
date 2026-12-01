using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.Browser;

/// Bloom Lens › 구글 이미지 검색: the picked area goes to Google Lens, whose answer is the results page to open. Only
/// this action sends the picture anywhere, and only when the user picks it.
internal static class ImageSearch
{
    /// Google Lens' upload form (the one lens.google.com's own page posts to). It answers a redirect to the results;
    /// not a documented API, so a failure falls back to the Lens page with the picture on the clipboard.
    private const string UploadUrl = "https://lens.google.com/v3/upload";

    public const string LensPage = "https://lens.google.com/";

    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
    {
        Timeout = TimeSpan.FromSeconds(20),
    };

    /// The results page for the PNG, or null when Google gave none; `reached` false when Google could not be reached at
    /// all (offline, no DNS, no answer in time), true when it answered without a page or the file could not be read.
    public static async Task<(string? results, bool reached)> Upload(string png)
    {
        byte[] bytes;
        try
        {
            bytes = await File.ReadAllBytesAsync(png);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write("image search: " + e.Message);
            return (null, true);
        }
        try
        {
            using var form = new MultipartFormDataContent();
            var image = new ByteArrayContent(bytes);
            image.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            form.Add(image, "encoded_image", Path.GetFileName(png));
            using var res = await Http.PostAsync(UploadUrl + "?hl=" + Lang.Code, form);
            if ((int)res.StatusCode is >= 300 and < 400 && res.Headers.Location is { } to)
                return ((to.IsAbsoluteUri ? to : new Uri(new Uri(UploadUrl), to)).AbsoluteUri, true);
            Log.Write($"image search: google answered {(int)res.StatusCode}");
            return (null, true);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException)
        {
            Log.Write("image search: " + e.GetType().Name + ": " + e.Message);
            return (null, false);
        }
    }
}
