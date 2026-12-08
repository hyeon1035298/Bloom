using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.Ocr;

/// The one door to the screen OCR: Lens, the pinned picture and translation all read through here. The engine is the
/// setting's (OcrEngine): the built-in RapidOCR, read in its own process (OcrReaderProcess) so none of ONNX Runtime
/// stays in Bloom, or Windows' own OCR. RapidOCR falls back to Windows' for a reading it can't do (a model missing, a
/// failed run, the reader stuck or gone), logged the first time, and for the rest of the run once it failed
/// OcrReaderProcess.MaxFailures times in a row.
internal static class Ocr
{
    public const string RapidEngine = "rapid";
    public const string WindowsEngine = "windows";

    private static int logged;

    /// Windows' OCR reads small screen text better twice as large; RapidOCR reads it at its own size (enlarged it was
    /// slower and no better: measured). ScreenGrab.ForOcr asks this.
    public static bool UpscalesSmallText => Settings.Current.OcrEngine == WindowsEngine;

    /// The text in a BGRA picture, line by line with where each line is (pixels of that picture); null when nothing could
    /// read it. `language` is an OcrLanguages tag, or null/"auto" for the automatic choice.
    public static async Task<OcrOutput?> Recognize(byte[] bgra, int width, int height, string? language)
    {
        if (Settings.Current.OcrEngine == WindowsEngine) return await Task.Run(() => WithWindows(bgra, width, height, language, false));
        if (!OcrReaderProcess.GaveUp)
        {
            try
            {
                return await OcrReaderProcess.Read(bgra, width, height, Pick(language), OcrLanguages.Find(language) is null).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                if (Interlocked.Exchange(ref logged, 1) == 0) Log.Error("ocr reader, reading with Windows OCR", e);
            }
        }
        return await Task.Run(() => WithWindows(bgra, width, height, language, true));
    }

    /// The language a setting reads with: the one it names, or for "auto" (and anything not in the list) the automatic
    /// one.
    public static OcrLanguage Pick(string? setting) =>
        OcrLanguages.Find(setting) ?? Automatic(Lang.Code, CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);

    /// "auto": Bloom's own language when it is Korean, Japanese or Chinese, else Windows' display language when it is in
    /// the list (Thai, French, …), else English. Bloom's English says little (it is also what a Thai Windows gets), so
    /// Windows' language decides then.
    public static OcrLanguage Automatic(string bloom, string windows) =>
        (bloom is "ko" or "ja" or "zh" ? OcrLanguages.Find(bloom) : null) ?? OcrLanguages.Find(windows) ?? OcrLanguages.Find("en")!;

    /// Windows' OCR with the language as its tag when that recognizer is installed, else the user's own languages.
    /// `enlarge`: small pictures are read twice as large here (they were not, for RapidOCR) and the lines given back in
    /// the picture's own pixels.
    internal static async Task<OcrOutput?> WithWindows(byte[] bgra, int width, int height, string? language, bool enlarge)
    {
        string? tag = OcrLanguages.Find(language) is { } l ? WinOcr.Languages().FirstOrDefault(t => OcrLanguages.Find(t)?.Tag == l.Tag) : null;
        var (px, w, h, scale) = enlarge ? ScreenGrab.Twice(bgra, width, height) : (bgra, width, height, 1);
        var r = await WinOcr.Recognize(px, w, h, tag);
        if (r is null || scale == 1) return r;
        return r with { Lines = r.Lines.ConvertAll(x => new OcrLine(x.Text, x.X / scale, x.Y / scale, x.Width / scale, x.Height / scale)) };
    }
}
