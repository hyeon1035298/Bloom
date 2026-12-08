using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.ML.OnnxRuntime;

namespace Bloom.Ocr;

/// The detection model (PP-OCRv5 mobile det): where the text is in a picture.
internal sealed class RapidOcrDetector : IDisposable
{
    /// The model's sides must be multiples of this.
    private const int Stride = 32;

    private readonly InferenceSession session;
    private readonly string input, output;

    public RapidOcrDetector(InferenceSession session)
    {
        this.session = session;
        input = session.InputMetadata.Keys.First();
        output = session.OutputMetadata.Keys.First();
    }

    /// The text boxes in `bgra` (w x h), in its pixels. The model reads the picture at its own size, each side rounded
    /// to a multiple of 32 (RapidOCR's limit_type "max": never enlarged). RapidOCR's default instead enlarges until the
    /// shorter side is 736: for screen text that cost ~10x the time and read worse (measured, 900x200 samples).
    public List<PixelBox> Find(byte[] bgra, int w, int h)
    {
        int dw = Math.Max(Stride, (int)Math.Round(w / (double)Stride) * Stride);
        int dh = Math.Max(Stride, (int)Math.Round(h / (double)Stride) * Stride);
        byte[] px = OcrPixels.Resize(bgra, w, h, dw, dh);
        var tensor = new float[3 * dw * dh];
        OcrPixels.Planes(px, dw, dh, tensor, 0, dw);
        using var value = OrtValue.CreateTensorValueFromMemory(tensor, new long[] { 1, 3, dh, dw });
        using var run = new RunOptions();
        using var results = session.Run(run, new[] { input }, new[] { value }, new[] { output });
        var shape = results[0].GetTensorTypeAndShape().Shape; // 1 x 1 x dh x dw
        int mh = (int)shape[2], mw = (int)shape[3];
        return TextBoxes.Find(results[0].GetTensorDataAsSpan<float>(), mw, mh, w, h);
    }

    public void Dispose() => session.Dispose();
}
