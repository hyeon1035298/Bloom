using System;

namespace Bloom.Ocr;

/// The OCR reader process could not read a picture and said why (a model missing, a failed run): it is still running.
internal sealed class OcrReaderException(string message) : Exception(message);
