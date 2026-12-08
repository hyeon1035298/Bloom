namespace Bloom.Ocr;

/// One reading of an area handed to the translation window (Bloom Lens's 번역): what the OCR read, the area's own pixels
/// (for 제자리 번역's colours) and how many times larger the picture the OCR read was (ScreenGrab.ForOcr).
internal sealed record OcrReading(OcrOutput Ocr, byte[] Pixels, double Scale);
