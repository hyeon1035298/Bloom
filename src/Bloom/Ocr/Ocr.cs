using System.Threading.Tasks;

namespace Bloom.Ocr;

/// The one door to the screen OCR: Lens, the pinned picture and translation all read through here.
/// (Being replaced: RapidOCR first, Windows' own OCR when it can't; see docs/plans/2026-12-08-rapid-ocr.md.)
internal static class Ocr
{
    /// The text in a BGRA picture, line by line with where each line is (pixels of that picture); null when nothing could
    /// read it. `language` is an OcrLanguages tag, or null/"auto" for the automatic choice.
    public static Task<OcrOutput?> Recognize(byte[] bgra, int width, int height, string? language) =>
        WinOcr.Recognize(bgra, width, height, language is OcrLanguages.Auto ? null : language);
}
