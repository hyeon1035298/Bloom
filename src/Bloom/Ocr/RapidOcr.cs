using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.ML.OnnxRuntime;

namespace Bloom.Ocr;

/// The built-in OCR: PaddleOCR's PP-OCRv5 mobile models (RapidOCR's ONNX copies, Ocr\ beside Bloom.exe) run by ONNX
/// Runtime on the CPU. The steps and numbers are RapidOCR 3.10's (Python) but for the detection size (RapidOcrDetector)
/// and the angle classifier, left out: screen text is upright. It runs in the OCR reader process (OcrReader), never in
/// Bloom's own. One reading at a time; the models load on first use, at most the detection one and KeptRecognizers
/// recognition ones, and go with the reader process.
internal static class RapidOcr
{
    /// The models' folder beside Bloom.exe.
    public const string Folder = "Ocr";

    public const string DetectionFile = "ch_PP-OCRv5_det_mobile.onnx";

    /// A recognition model's file (korean, ch, latin, th).
    public static string RecognitionFile(string model) => model + "_PP-OCRv5_rec_mobile.onnx";

    /// A read line scoring under this is dropped (text_score).
    public const float MinScore = 0.5f;

    /// A picture with a longer side than this is made smaller first. RapidOCR's own is 2000, which shrinks a 2560 x 1440
    /// screen and the small text on it (measured: 10% of the characters wrong against 0.7% as it is, in about the same
    /// time); 4096 takes any single screen up to 4K as it is.
    public const int MaxSide = 4096;

    /// A picture with a shorter side than this is enlarged first (min_side_len).
    public const int MinSide = 30;

    /// A picture this low, or wider than WideRatio times its height, gets black rows above and below before the
    /// detection (use_vertical_padding, min_height, width_height_ratio): a strip of one line reads better with room.
    private const int MinHeight = 30;

    private const double WideRatio = 8;

    /// ONNX Runtime threads per reading. Bloom waits in the background, so a modest number: a 900 x 200 block read in
    /// ~100 ms with 1, ~60 with 2 and ~45 with 4 (measured); 2 keeps most of the gain.
    public const int Threads = 2;

    /// Recognition models kept loaded (13 to 19 MB each): all of them, as 자동 may read one page with each (unsure text
    /// no other model reads better is read again with every one, reading after reading; with fewer kept each of those
    /// readings loaded them from disk again). Only the reader process holds them, and it ends when idle.
    public static readonly int KeptRecognizers = AutoModels.Models.Count;

    private static readonly object Gate = new();
    private static RapidOcrDetector? detector;
    private static readonly List<RapidOcrRecognizer> recognizers = new(); // the last used first
    private static readonly HashSet<string> Broken = new(StringComparer.OrdinalIgnoreCase);

    /// The model that read most lines of the last automatic reading, where the next one starts (AutoModels).
    private static string? remembered;

    /// The other models that won lines of the last automatic reading (a page in more than one script): the next reading
    /// reads its unsure lines with them even when they are too few to look foreign, or the smaller script would be lost
    /// once the reading starts with the remembered model.
    private static string[] alsoWon = [];

    /// The full path of a model file.
    public static string PathOf(string file) => Path.Combine(AppContext.BaseDirectory, Folder, file);

    /// The text in `bgra` (w x h) read with `language`'s model, lines in that picture's pixels; empty when there is
    /// none. `automatic`: `language` is the 자동 choice, and the text may pick other models (AutoModels). Throws when a
    /// model is missing or won't load (then not tried again this run) or a run fails.
    public static OcrOutput Read(byte[] bgra, int w, int h, OcrLanguage language, bool automatic = false)
    {
        lock (Gate) return Run(bgra, w, h, language, automatic);
    }

    /// The models loaded now, the last used first (tests).
    public static IReadOnlyList<string> LoadedRecognizers
    {
        get
        {
            lock (Gate) return recognizers.ConvertAll(r => r.Model);
        }
    }

    /// Lets the models go and ONNX Runtime's environment with them (the tests: the reader process just ends). The next
    /// reading loads it all again.
    public static void Release()
    {
        lock (Gate)
        {
            detector?.Dispose();
            detector = null;
            recognizers.ForEach(r => r.Dispose());
            recognizers.Clear();
            remembered = null;
            alsoWon = [];
            if (OrtEnv.IsCreated) OrtEnv.Instance().Dispose();
        }
    }

    /// Whether models are loaded now (tests, measuring).
    public static bool Loaded
    {
        get
        {
            lock (Gate) return detector is not null || recognizers.Count > 0;
        }
    }

    private static OcrOutput Run(byte[] bgra, int w, int h, OcrLanguage language, bool automatic)
    {
        var det = detector ??= new RapidOcrDetector(Open(DetectionFile));
        string first = automatic && remembered is { } r ? r : language.Model;
        var rec = Recognizer(first); // before anything is found: a missing model throws even for an empty picture

        // RapidOCR's preprocess_img and apply_vertical_padding; the boxes come back through both
        var (px, pw, ph) = Bounded(bgra, w, h);
        int pad = 0;
        if (ph <= MinHeight || pw / (double)ph > WideRatio)
        {
            pad = Math.Abs(Math.Max((int)(pw / WideRatio), MinHeight) * 2 - ph) / 2;
            px = OcrPixels.PadRows(px, pw, ph, pad);
        }
        int padded = ph + 2 * pad;

        var boxes = det.Find(px, pw, padded);
        var read = new List<(PixelBox, string)>();
        string readWith = first;
        if (boxes.Count > 0)
        {
            var texts = rec.Read(px, pw, boxes);
            if (automatic) readWith = ReadAgain(px, pw, boxes, texts, first, language.Model);
            double sx = w / (double)pw, sy = h / (double)ph;
            for (int i = 0; i < boxes.Count; i++)
            {
                var (text, score) = texts[i];
                if (text.Trim().Length == 0 || score < MinScore) continue;
                var b = boxes[i];
                read.Add((new PixelBox(Back(b.X0, 0, sx, w), Back(b.Y0, pad, sy, h), Back(b.X1, 0, sx, w), Back(b.Y1, pad, sy, h)), text));
            }
        }
        var lines = TextLines.Merge(read);
        string all = string.Join("\n", lines.ConvertAll(l => l.Text));
        return new OcrOutput(all, lines, automatic ? AutoModels.LanguageOf(readWith, language, all).Tag : language.Tag);
    }

    /// An automatic reading's lines (`texts`, read with `first`) read again with the other models when most of them are
    /// unsure (or with the models that also won lines last time), each unsure line keeping its best reading (in place).
    /// Remembers and returns the model most lines were read with.
    private static string ReadAgain(byte[] px, int pw, List<PixelBox> boxes, (string text, float score)[] texts, string first, string own)
    {
        var models = new string[boxes.Count];
        Array.Fill(models, first);
        var trust = new float[boxes.Count];
        for (int i = 0; i < boxes.Count; i++) trust[i] = AutoModels.Trust(texts[i], boxes[i]);
        var others = AutoModels.LooksForeign(trust) ? AutoModels.Others(first, own) : alsoWon.Where(m => m != first);
        foreach (string model in others)
        {
            var unsure = Enumerable.Range(0, boxes.Count).Where(i => trust[i] < AutoModels.Sure).ToList();
            if (unsure.Count == 0) break;
            var again = Recognizer(model).Read(px, pw, unsure.ConvertAll(i => boxes[i]));
            for (int k = 0; k < unsure.Count; k++)
            {
                int i = unsure[k];
                float t = AutoModels.Trust(again[k], boxes[i]);
                if (t <= trust[i]) continue;
                texts[i] = again[k];
                trust[i] = t;
                models[i] = model;
            }
        }
        string winner = AutoModels.Winner(models, first);
        remembered = winner == own ? null : winner;
        alsoWon = models.Distinct().Where(m => m != winner).ToArray();
        return winner;
    }

    /// The recognition model `model`, loaded if it isn't; the one used longest ago goes past KeptRecognizers.
    private static RapidOcrRecognizer Recognizer(string model)
    {
        int at = recognizers.FindIndex(r => r.Model == model);
        RapidOcrRecognizer rec;
        if (at >= 0)
        {
            rec = recognizers[at];
            recognizers.RemoveAt(at);
        }
        else rec = new RapidOcrRecognizer(model, Open(RecognitionFile(model)));
        recognizers.Insert(0, rec);
        while (recognizers.Count > KeptRecognizers)
        {
            recognizers[^1].Dispose();
            recognizers.RemoveAt(recognizers.Count - 1);
        }
        return rec;
    }

    /// A box edge of the prepared picture in the given one's pixels (map_boxes_to_original).
    private static int Back(int v, int pad, double scale, int size) => (int)Math.Clamp(Math.Round((v - pad) * scale), 0, size);

    /// The picture within MaxSide and MinSide (RapidOCR's resize_image_within_bounds, sides rounded to 32 when resized).
    private static (byte[] px, int w, int h) Bounded(byte[] bgra, int w, int h)
    {
        int max = Math.Max(w, h), min = Math.Min(w, h);
        double ratio = max > MaxSide ? MaxSide / (double)max : min < MinSide ? MinSide / (double)min : 1;
        if (ratio == 1) return (bgra, w, h);
        int dw = Math.Max(32, (int)Math.Round((int)(w * ratio) / 32.0) * 32), dh = Math.Max(32, (int)Math.Round((int)(h * ratio) / 32.0) * 32);
        return (OcrPixels.Resize(bgra, w, h, dw, dh), dw, dh);
    }

    private static InferenceSession Open(string file)
    {
        string path = PathOf(file);
        if (Broken.Contains(path)) throw new InvalidOperationException(file + " failed to load before");
        try
        {
            if (!File.Exists(path)) throw new FileNotFoundException("missing OCR model", path);
            using var options = new SessionOptions
            {
                IntraOpNumThreads = Threads,
                InterOpNumThreads = 1,
                ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
                GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
                // as RapidOCR: no arena. With it a block read in ~55 ms instead of ~65 but the process held 180 MB
                // more, and 800 MB after one full screen, until the session went (measured)
                EnableCpuMemArena = false,
                // planned buffers per input size: costs no memory once a run ends, ~65 ms a block against ~100 without
                EnableMemoryPattern = true,
                LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_FATAL,
            };
            return new InferenceSession(path, options);
        }
        catch
        {
            Broken.Add(path);
            throw;
        }
    }
}
