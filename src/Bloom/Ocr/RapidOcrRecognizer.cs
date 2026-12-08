using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.ML.OnnxRuntime;

namespace Bloom.Ocr;

/// A recognition model (PP-OCRv5 mobile rec, one per script): the text in each box, as RapidOCR's TextRecognizer reads
/// it: every box cut out at height 48, its width following its shape, six at a time, the narrowest first.
internal sealed class RapidOcrRecognizer : IDisposable
{
    /// The model's input height.
    public const int Height = 48;

    /// The narrowest a batch is laid out (RapidOCR's rec_img_shape 3 x 48 x 320): its width over Height.
    private const double MinRatio = 320.0 / Height;

    /// Boxes read in one run (rec_batch_num).
    private const int Batch = 6;

    /// A box this many times taller than wide is turned a quarter (get_rotate_crop_image: a vertical crop).
    private const double TurnRatio = 1.5;

    private readonly InferenceSession session;
    private readonly string input, output;
    private readonly CtcDecoder decoder;

    /// The model's key (korean, ch, latin, th).
    public string Model { get; }

    public RapidOcrRecognizer(string model, InferenceSession session)
    {
        Model = model;
        this.session = session;
        input = session.InputMetadata.Keys.First();
        output = session.OutputMetadata.Keys.First();
        decoder = CtcDecoder.FromMetadata(session.ModelMetadata.CustomMetadataMap[CtcDecoder.MetadataKey]);
    }

    /// The text and score of each box of `bgra` (w wide), in the boxes' order.
    public (string text, float score)[] Read(byte[] bgra, int w, IReadOnlyList<PixelBox> boxes)
    {
        var crops = new (byte[] px, int w, int h)[boxes.Count];
        for (int i = 0; i < boxes.Count; i++)
        {
            var b = boxes[i];
            byte[] px = OcrPixels.Crop(bgra, w, b);
            crops[i] = b.Height >= b.Width * TurnRatio ? (OcrPixels.TurnLeft(px, b.Width, b.Height), b.Height, b.Width) : (px, b.Width, b.Height);
        }
        var results = new (string, float)[boxes.Count];
        // the narrowest first, so the boxes of one batch are padded to about the same width
        int[] order = Enumerable.Range(0, crops.Length).OrderBy(i => crops[i].w / (double)crops[i].h).ToArray();
        for (int start = 0; start < order.Length; start += Batch)
        {
            int count = Math.Min(Batch, order.Length - start);
            double maxRatio = MinRatio;
            for (int k = 0; k < count; k++)
            {
                var c = crops[order[start + k]];
                maxRatio = Math.Max(maxRatio, c.w / (double)c.h);
            }
            int width = (int)(Height * maxRatio);
            int plane = Height * width;
            var tensor = new float[count * 3 * plane];
            for (int k = 0; k < count; k++)
            {
                var c = crops[order[start + k]];
                int rw = Math.Min(width, (int)Math.Ceiling(Height * (c.w / (double)c.h)));
                byte[] px = OcrPixels.Resize(c.px, c.w, c.h, rw, Height);
                OcrPixels.Planes(px, rw, Height, tensor, k * 3 * plane, width);
            }
            using var value = OrtValue.CreateTensorValueFromMemory(tensor, new long[] { count, 3, Height, width });
            using var run = new RunOptions();
            using var outputs = session.Run(run, new[] { input }, new[] { value }, new[] { output });
            var shape = outputs[0].GetTensorTypeAndShape().Shape; // count x steps x classes
            int steps = (int)shape[1], classes = (int)shape[2];
            if (classes != decoder.Classes) throw new InvalidOperationException($"{Model}: {classes} classes, {decoder.Classes} characters");
            var probs = outputs[0].GetTensorDataAsSpan<float>();
            for (int k = 0; k < count; k++) results[order[start + k]] = decoder.Decode(probs.Slice(k * steps * classes, steps * classes), steps);
        }
        return results;
    }

    public void Dispose() => session.Dispose();
}
