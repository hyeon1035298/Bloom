using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Core;

namespace Bloom.Browser;

/// Bloom Lens › 구글 이미지 검색: the picked area goes to Google Lens from the browser itself. Google ties an upload to the
/// client that sent it, so a picture Bloom posted over its own connection showed in the browser as expired or not the
/// account's; instead Bloom writes a page holding the picture whose form the browser posts. Only this action sends the
/// picture anywhere, and only when the user picks it.
internal static partial class ImageSearch
{
    /// Google Lens' upload form (the one lens.google.com's own page posts to), answered with a redirect to the results;
    /// not a documented API, so the page also tells how to search by hand.
    private const string UploadUrl = "https://lens.google.com/v3/upload";

    public const string LensPage = "https://lens.google.com/";

    /// How long a page stays after the browser was handed it: time for a browser that was closed to start and read it.
    /// Pages a quit or crash left go at the next search and at start, so no screenshot stays on disk.
    public static readonly TimeSpan PageKept = TimeSpan.FromMinutes(2);

    private const string PagePattern = "google-*.html";

    /// Google Lens refuses an upload past some size (a 25 MB picture was answered 413), so a Lens copy bigger than this
    /// goes as a JPEG at most MaxSide across, which Lens finds the same things in.
    internal const long MaxBytes = 8 * 1024 * 1024;

    internal const int MaxSide = 2560;

    [GeneratedRegex("^[A-Za-z]{2,3}(-[A-Za-z]{2,4})?$")]
    private static partial Regex LanguageTag();

    /// Google's hl for a Bloom language (zh is Simplified Chinese); anything that is not a language tag is English.
    internal static string Hl(string lang) => lang == "zh" ? "zh-CN" : LanguageTag().IsMatch(lang) ? lang : "en";

    /// The page for `png` written into `dir` (with the search pages older than PageKept gone first): its path, or null
    /// when the picture can't be read or the page can't be written.
    public static string? WritePage(string png, string dir, string lang)
    {
        Sweep(dir, PageKept);
        string page = Path.Combine(dir, $"google-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.html");
        FileStream from;
        try
        {
            from = File.OpenRead(png);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write("image search: " + e.Message);
            return null;
        }
        using (from)
            try
            {
                var (picture, type) = Sendable(from);
                using (picture)
                {
                    Directory.CreateDirectory(dir);
                    using var to = new FileStream(page, FileMode.CreateNew);
                    Page(picture, to, lang, type);
                }
                return page;
            }
            // the decoder and encoder that shrink a large picture refuse odd or huge ones in several ways (COMException among them)
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or ArgumentException
                                          or InvalidOperationException or System.Runtime.InteropServices.ExternalException or OutOfMemoryException)
            {
                Log.Write("image search: " + e.Message);
                Remove(page); // half-written
                return null;
            }
    }

    /// The picture as it is sent: the PNG itself, or past MaxBytes a JPEG of it at most MaxSide across.
    private static (Stream picture, string type) Sendable(FileStream png)
    {
        if (png.Length <= MaxBytes) return (png, "image/png");
        BitmapSource frame = BitmapDecoder.Create(png, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        double scale = Math.Min(1, (double)MaxSide / Math.Max(frame.PixelWidth, frame.PixelHeight));
        if (scale < 1) frame = new TransformedBitmap(frame, new ScaleTransform(scale, scale));
        var jpeg = new JpegBitmapEncoder { QualityLevel = 90 };
        jpeg.Frames.Add(BitmapFrame.Create(frame));
        var bytes = new MemoryStream();
        jpeg.Save(bytes);
        bytes.Position = 0;
        return (bytes, "image/jpeg");
    }

    /// The page: the picture as a data: image, a form posting it as encoded_image to the upload address, and a script that
    /// puts the picture into the form and sends it at once. Without script (or a browser without DataTransfer), and when
    /// the user goes back to the page, the picture stays with a line saying to drag it onto Google Lens and a link there.
    /// The picture is streamed as base64, never held whole as text.
    internal static void Page(Stream picture, Stream to, string lang, string type = "image/png")
    {
        string hl = Hl(lang);
        string Html(string text) => WebUtility.HtmlEncode(text);
        string title = Html(Tr("Google 렌즈", "Google Lens")), sending = Html(Tr("Google 렌즈로 이미지 보내는 중", "Sending the image to Google Lens")),
            byHand = Html(Tr("이미지를 자동으로 보내지 못했습니다. Google 렌즈를 열고 이 이미지를 끌어다 놓으세요.", "Could not send the image automatically. Open Google Lens and drag this image onto it.")),
            open = Html(Tr("Google 렌즈 열기", "Open Google Lens"));
        string head = $$"""
            <!doctype html>
            <html lang="{{Html(hl)}}">
            <head>
            <meta charset="utf-8">
            <meta http-equiv="Content-Security-Policy" content="default-src 'none'; img-src data:; style-src 'unsafe-inline'; script-src 'unsafe-inline'; base-uri 'none'">
            <meta name="referrer" content="no-referrer">
            <meta name="viewport" content="width=device-width">
            <title>{{title}}</title>
            <style>
            :root { color-scheme: light dark; }
            body { font: 15px/1.6 "Segoe UI", "Malgun Gothic", "Yu Gothic UI", "Microsoft YaHei UI", sans-serif; max-width: 720px; margin: 48px auto; padding: 0 24px; }
            img { display: block; max-width: 100%; max-height: 60vh; margin-top: 20px; border-radius: 8px; }
            </style>
            </head>
            <body>
            <form id="f" method="post" enctype="multipart/form-data" action="{{Html(UploadUrl + "?hl=" + Uri.EscapeDataString(hl))}}"><input id="i" type="file" name="encoded_image" hidden></form>
            <p id="w" hidden>{{sending}}</p>
            <p id="m">{{byHand}} <a href="{{LensPage}}">{{open}}</a></p>
            <img id="p" alt="" src="data:{{(type == "image/jpeg" ? "image/jpeg" : "image/png")}};base64,
            """;
        const string Tail = """
            ">
            <script>
            try {
              var nav = performance.getEntriesByType('navigation')[0];
              if (!nav || nav.type !== 'back_forward') {
                var s = document.getElementById('p').src, type = s.slice(5, s.indexOf(';')), b = atob(s.slice(s.indexOf(',') + 1)), a = new Uint8Array(b.length);
                for (var n = 0; n < b.length; n++) a[n] = b.charCodeAt(n);
                var t = new DataTransfer();
                t.items.add(new File([a], 'image.' + type.split('/')[1], { type: type }));
                var i = document.getElementById('i');
                i.files = t.files;
                if (i.files.length === 1) {
                  document.getElementById('m').hidden = true;
                  document.getElementById('w').hidden = false;
                  document.getElementById('f').submit();
                }
              }
            } catch (e) {}
            window.addEventListener('pageshow', function (e) {
              if (e.persisted) {
                document.getElementById('w').hidden = true;
                document.getElementById('m').hidden = false;
              }
            });
            </script>
            </body>
            </html>

            """;
        var utf8 = new UTF8Encoding(false);
        to.Write(utf8.GetBytes(head));
        using (var base64 = new CryptoStream(to, new ToBase64Transform(), CryptoStreamMode.Write, leaveOpen: true))
            picture.CopyTo(base64);
        to.Write(utf8.GetBytes(Tail));
    }

    /// The search pages in `dir` older than `age` go (all of them at start); one a reader holds stays for the next time.
    public static void Sweep(string dir, TimeSpan age)
    {
        try
        {
            if (!Directory.Exists(dir)) return;
            var cut = DateTime.UtcNow - age;
            foreach (string page in Directory.EnumerateFiles(dir, PagePattern))
                if (File.GetLastWriteTimeUtc(page) <= cut) Remove(page);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write("image search sweep: " + e.Message);
        }
    }

    /// The page goes once the browser has had PageKept to read it.
    public static async Task RemoveLater(string page)
    {
        await Task.Delay(PageKept).ConfigureAwait(false);
        Remove(page);
    }

    public static void Remove(string page)
    {
        try
        {
            File.Delete(page);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write("image search: a page stays until the next search: " + e.Message);
        }
    }
}
