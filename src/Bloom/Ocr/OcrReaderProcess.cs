using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.Ocr;

/// Bloom's side of the OCR reader process (OcrReader): started on the first RapidOCR reading, used while readings keep
/// coming, and gone after OcrReader.IdleExit without one (it ends itself; Bloom lets it go a little sooner, so a
/// request never meets a reader that is just ending). One reading at a time. A reading that fails throws: no reply in
/// ReadTimeout (the reader is killed), the reader gone or garbled (it is started again next time), or an error it
/// replied with. After MaxFailures in a row GaveUp is set for the rest of the run.
internal static class OcrReaderProcess
{
    /// The longest a reading may take, as WinOcr's (a full 4K screen takes ~1 s).
    public static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(15);

    /// An automatic reading may read its lines with every recognition model (AutoModels), once for a page in another
    /// script: that much longer.
    public static readonly TimeSpan AutoReadTimeout = ReadTimeout * AutoModels.Models.Count;

    /// A reader idle this long is let go before the next request rather than sent one.
    private static readonly TimeSpan StartMargin = TimeSpan.FromSeconds(5);

    /// Failed readings in a row after which RapidOCR is not tried again this run.
    public const int MaxFailures = 3;

    /// The exe to start: Bloom.exe next to this assembly unless set (the tests).
    public static string? ExePath { get; set; }

    private static readonly SemaphoreSlim Turn = new(1, 1);
    private static readonly object Gate = new();
    private static Process? process;
    private static long lastUse;
    private static int failures;

    /// RapidOCR failed MaxFailures times in a row: Ocr reads with Windows OCR for the rest of the run.
    public static bool GaveUp => Volatile.Read(ref failures) >= MaxFailures;

    /// The running reader, or null (measuring, tests).
    public static Process? Current
    {
        get
        {
            lock (Gate) return process is { HasExited: false } ? process : null;
        }
    }

    /// The text in `bgra` (w x h) as the reader reads it with `language`'s model; `automatic`: `language` is the 자동
    /// choice, and the text may pick other models (AutoModels).
    public static async Task<OcrOutput> Read(byte[] bgra, int w, int h, OcrLanguage language, bool automatic = false)
    {
        // a picture the request can't carry is this reading's alone: the reader is not blamed for it
        if (w <= 0 || h <= 0 || (long)w * h > OcrReaderProtocol.MaxPixels) throw new ArgumentOutOfRangeException(nameof(w), $"{w} x {h}");
        await Turn.WaitAsync().ConfigureAwait(false);
        try
        {
            Task<OcrOutput>? exchange = null;
            OcrOutput reading;
            try
            {
                // off the caller's thread (often the UI's): starting it, or waiting up to 5 s for the old one to end
                Process p = await Task.Run(Ready).ConfigureAwait(false);
                exchange = Task.Run(() =>
                {
                    OcrReaderProtocol.WriteRequest(p.StandardInput.BaseStream, language.Tag, w, h, bgra, automatic);
                    return OcrReaderProtocol.ReadReply(p.StandardOutput.BaseStream);
                });
                reading = await exchange.WaitAsync(automatic ? AutoReadTimeout : ReadTimeout).ConfigureAwait(false);
            }
            catch (OcrReaderException)
            {
                Failed(false); // it answered: still fine for the next reading
                throw;
            }
            catch (Exception)
            {
                Failed(true); // not started, timed out, gone or garbled: not trusted again
                _ = exchange?.ContinueWith(t => t.Exception, TaskScheduler.Default); // its own end, once the kill breaks the pipe
                throw;
            }
            Volatile.Write(ref failures, 0);
            Interlocked.Exchange(ref lastUse, Environment.TickCount64);
            return reading;
        }
        finally
        {
            Turn.Release();
        }
    }

    /// Lets the reader go now (closing its stdin ends it; killed if it is still there 5 s on).
    public static void Stop()
    {
        Process? p;
        lock (Gate)
        {
            p = process;
            process = null;
        }
        if (p is null) return;
        try
        {
            p.StandardInput.Close();
            if (!p.WaitForExit(5000)) p.Kill();
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or Win32Exception)
        {
            /* gone already */
        }
        p.Dispose();
    }

    /// The reader to send to: the running one unless it is gone or about to end idle, else a new one.
    private static Process Ready()
    {
        lock (Gate)
        {
            if (process is { HasExited: false } && Environment.TickCount64 - Interlocked.Read(ref lastUse) < (OcrReader.IdleExit - StartMargin).TotalMilliseconds) return process;
        }
        Stop();
        var psi = new ProcessStartInfo(Exe())
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        psi.ArgumentList.Add(OcrReader.Arg);
        psi.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
        // what it could not reply with (a broken pipe, a malformed request) goes to Bloom's log, tagged
        p.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is { Length: > 0 } line) Log.Write("[ocr reader] " + line);
        };
        try
        {
            _ = Bloom.Ai.ChildProcess.Launching(p.Start); // under the launch gate: it inherits no other launch's pipe ends
        }
        catch
        {
            p.Dispose();
            throw;
        }
        p.BeginErrorReadLine();
        lock (Gate) process = p;
        Interlocked.Exchange(ref lastUse, Environment.TickCount64);
        return p;
    }

    /// A failed reading: counted, the reader killed when it can't be trusted, and the run given up on at MaxFailures.
    private static void Failed(bool kill)
    {
        if (kill)
        {
            Process? p;
            lock (Gate)
            {
                p = process;
                process = null;
            }
            try
            {
                p?.Kill(); // it starts nothing of its own: no tree to walk
            }
            catch (Exception e) when (e is InvalidOperationException or Win32Exception)
            {
                /* gone already */
            }
            p?.Dispose();
        }
        if (Interlocked.Increment(ref failures) == MaxFailures) Log.Write($"[ocr reader] {MaxFailures} readings failed in a row: Windows OCR for the rest of this run");
    }

    private static string Exe()
    {
        if (ExePath is { } set) return set;
        string? self = Environment.ProcessPath;
        if (self is not null && Path.GetFileName(self).Equals("Bloom.exe", StringComparison.OrdinalIgnoreCase)) return self;
        return Path.Combine(Path.GetDirectoryName(typeof(OcrReaderProcess).Assembly.Location) ?? AppContext.BaseDirectory, "Bloom.exe");
    }
}
