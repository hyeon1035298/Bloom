using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Bloom.Ocr;

/// The OCR reader process: `Bloom.exe --ocr-reader <Bloom's pid>`, started by OcrReaderProcess. RapidOCR (ONNX Runtime
/// and the models) runs here and nowhere in Bloom, so all its memory goes back to Windows when this process ends:
/// in Bloom itself ~16 MB stayed after the models were let go (the library, its environment and the heap it leaves).
/// Requests come on stdin and replies go to stdout (OcrReaderProtocol), one at a time. It ends when stdin closes,
/// when Bloom's process ends, or after IdleExit without a request. Nothing else of Bloom starts (no window, settings,
/// log or single-instance check); a failure it can't reply with goes to stderr, which Bloom logs.
internal static class OcrReader
{
    public const string Arg = "--ocr-reader";

    /// How long it waits for the next request before it ends (live translation reads every second or two).
    public static readonly TimeSpan IdleExit = TimeSpan.FromSeconds(60);

    public static int Run(string[] args)
    {
        if (args.Length != 2 || !int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out int parent))
        {
            Console.Error.WriteLine("usage: " + Arg + " <pid>");
            return 2;
        }
        WatchParent(parent);
        OcrRuntime.Load();
        using var input = Console.OpenStandardInput();
        using var output = Console.OpenStandardOutput();
        try
        {
            while (true)
            {
                var next = Task.Run(() => OcrReaderProtocol.ReadRequest(input));
                if (!next.Wait(IdleExit)) return 0; // idle: the models go with the process
                if (next.Result is not { } r) return 0; // Bloom closed stdin
                OcrOutput reading;
                try
                {
                    reading = RapidOcr.Read(r.bgra, r.width, r.height, OcrLanguages.Find(r.language) ?? Ocr.Automatic("en", "en"), r.automatic);
                }
                catch (Exception e)
                {
                    OcrReaderProtocol.WriteError(output, $"{e.GetType().Name}: {e.Message}");
                    continue;
                }
                OcrReaderProtocol.WriteReply(output, reading);
            }
        }
        catch (Exception e)
        {
            // a broken pipe or a malformed request: nothing to reply on
            Console.Error.WriteLine($"{e.GetType().Name}: {(e as AggregateException)?.InnerException?.Message ?? e.Message}");
            return 1;
        }
    }

    /// Ends this process when Bloom's ends (stdin closing covers that too, unless something else holds the pipe).
    private static void WatchParent(int pid)
    {
        Process bloom;
        try
        {
            bloom = Process.GetProcessById(pid);
        }
        catch (ArgumentException)
        {
            Environment.Exit(0); // gone already
            return;
        }
        var thread = new Thread(() =>
        {
            bloom.WaitForExit();
            Environment.Exit(0);
        })
        { IsBackground = true, Name = "ocr reader parent" };
        thread.Start();
    }
}
