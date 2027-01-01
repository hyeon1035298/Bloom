using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Bloom.Core;
using Bloom.Native;
using Bloom.Ui;

namespace Bloom.App;

/// Isolated demo only. Sample WPF's own visual, never a desktop DC. This can detect a late
/// layout or empty WPF frame, not a failed presentation by DWM or the separate glass surface.
internal static class LauncherFrameBench
{
    private sealed record Sample(LauncherFrame Frame, double Ms, int Cloak, double Opacity, BitmapSource Image);

    public static async Task Run(Host host, int rounds)
    {
        var report = new StringBuilder();
        try
        {
            if (!Paths.IsDev || !Unattended.On || !host.Opt.Demo || !host.Opt.NoHook || !host.Opt.NoTray)
                throw new InvalidOperationException("Requires --demo --data <scratch> --no-hook --no-tray --qa-summon <n>.");
            // Host schedules the bench before Prewarm; exercise the first real summons, not a QA window.
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var w = host.Window;
            if (w.IsVisible) throw new InvalidOperationException("Start with the launcher hidden.");
            for (int i = 1; i <= rounds; i++)
            {
                if (i > 1) MemoryTrim.Now();
                await Open(host, report, $"{i}-cold", fromKey: true);
                w.Dismiss();
                await Open(host, report, $"{i}-warm");
                host.OpenView(Mode.Calendar);
                await Task.Delay(250);
                var clock = Stopwatch.StartNew();
                w.Go(Mode.Root);
                string back = $"{i}-back";
                report.AppendLine($"{back} {clock.Elapsed.TotalMilliseconds:0.0}ms");
                clock.Restart();
                await Compare(w, back, report, clock, [Read(w, clock)], guarded: false);
                host.OpenView(Mode.Calendar);
                await Task.Delay(250);
                w.Dismiss();
                await Open(host, report, $"{i}-tool");
                w.Dismiss();
                host.OpenView(Mode.Calendar);
                w.Dismiss(); // cancel an opening and reopen without a dispatcher turn
                await Open(host, report, $"{i}-interrupt");
                if (w.QaOpenUsage())
                {
                    await Task.Delay(250);
                    w.Dismiss();
                    await Open(host, report, $"{i}-usage", fromKey: true);
                    if (!w.HomeForQa.IsVisible) throw new InvalidOperationException("Usage tab survived dismissal.");
                }
                w.Dismiss();
            }
        }
        catch (Exception e)
        {
            report.AppendLine("FAIL " + e.GetType().Name + ": " + e.Message);
        }
        finally
        {
            try
            {
                if (Paths.IsDev) await File.WriteAllTextAsync(Paths.In("open-frames.txt"), report.ToString());
            }
            finally { host.Quit(); }
        }
    }

    private static async Task Open(Host host, StringBuilder report, string name, bool fromKey = false)
    {
        var w = host.Window;
        var samples = new List<Sample>();
        var clock = new Stopwatch();
        var first = new TaskCompletionSource<SummonTrace.Result>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Finished(SummonTrace.Result result)
        {
            try
            {
                clock.Start();
                samples.Add(Read(w, clock));
                first.TrySetResult(result);
            }
            catch (Exception e) { first.TrySetException(e); }
        }
        SummonTrace.Finished += Finished;
        SummonTrace.Result trace;
        try
        {
            if (fromKey) await Task.Run(host.SummonByKey);
            else host.Summon();
            trace = await first.Task.WaitAsync(TimeSpan.FromSeconds(4));
        }
        finally { SummonTrace.Finished -= Finished; }
        report.AppendLine($"{name} {SummonTrace.Line(trace)}");
        await Compare(w, name, report, clock, samples, trace.Steps.Any(s => s.Step == "guard"));
    }

    private static async Task Compare(Launcher w, string name, StringBuilder report, Stopwatch clock, List<Sample> samples, bool guarded)
    {
        TimeSpan? previous = null;
        for (int i = 0; i < 2; i++)
        {
            var frame = new TaskCompletionSource<TimeSpan>(TaskCreationOptions.RunContinuationsAsynchronously);
            void Next(object? sender, EventArgs e)
            {
                if (e is RenderingEventArgs tick && previous != tick.RenderingTime) frame.TrySetResult(tick.RenderingTime);
            }
            CompositionTarget.Rendering += Next;
            try { previous = await frame.Task.WaitAsync(TimeSpan.FromSeconds(2)); }
            finally { CompositionTarget.Rendering -= Next; }
            samples.Add(Read(w, clock));
        }
        await Task.Delay(300);
        samples.Add(Read(w, clock));
        var last = samples[^1];
        var reference = Pixels(last.Image);
        bool failed = guarded, review = false;
        for (int i = 0; i < samples.Count; i++)
        {
            var at = samples[i];
            bool same = at.Frame.Bounds == last.Frame.Bounds && at.Frame.Body == last.Frame.Body;
            bool home = at.Frame.HomeDraw.HasValue && at.Frame.Matches(at.Frame);
            var pixels = at == last ? reference : Pixels(at.Image);
            bool flat = Flat(pixels);
            failed |= !same || !home || flat || at.Cloak != 0 || at.Opacity != 1;
            double change = same ? SummonBench.Changed(pixels, reference) : double.NaN;
            review |= change > 1;
            report.AppendLine($"  {i} +{at.Ms:0.0}ms appCloak={at.Cloak} opacity={at.Opacity:0.00} home={home} stable={same} flat={flat} changed={change:0.00}% {at.Frame}");
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(at.Image));
            using var file = File.Create(Paths.In($"open-{name}-{i}.png"));
            encoder.Save(file);
        }
        report.AppendLine(failed ? "FAIL geometry, view, visibility or guard" : review ? "REVIEW pixel change" : "OK geometry, view and visibility");
    }

    private static Sample Read(Launcher w, Stopwatch clock)
    {
        double ms = clock.Elapsed.TotalMilliseconds;
        var state = w.CurrentFrame();
        var frame = w.FrameForQa;
        int cloak = Win32.DwmGetWindowAttribute(w.Handle, Win32.DWMWA_CLOAKED, out int flags, sizeof(int)) == 0
            ? flags & 1 : -1; // shell cloaking on another desktop is independent of the app's cloak
        var dpi = VisualTreeHelper.GetDpi(frame);
        var image = new RenderTargetBitmap(state.Bounds.Width, state.Bounds.Height, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        image.Render(frame);
        image.Freeze();
        return new(state, ms, cloak, w.IsShowing && frame.IsVisible ? w.Opacity * frame.Opacity : 0, image);
    }

    private static bool Flat(byte[] pixels)
    {
        for (int i = 4; i < pixels.Length; i++)
            if (pixels[i] != pixels[i % 4]) return false;
        return true;
    }

    private static byte[] Pixels(BitmapSource image)
    {
        int stride = image.PixelWidth * 4;
        var bytes = new byte[stride * image.PixelHeight];
        image.CopyPixels(bytes, stride, 0);
        return bytes;
    }
}
