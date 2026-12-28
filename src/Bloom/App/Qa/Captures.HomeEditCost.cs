using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Threading;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set homeedit-cost`: what 홈 편집 costs, with no picture taken. The home as the data folder's settings.json lays
/// it out, put into 홈 편집 and out of it EditRounds times: the time from the call to its return, to the first frame laid
/// out and to the dispatcher at rest, and what the process holds before the first and after each of them. In
/// homeedit-cost.txt.
internal static partial class Captures
{
    private const int EditRounds = 12;

    private static async Task HomeEditCost(Host host, Launcher w, string dir)
    {
        var log = new StringBuilder();
        for (int i = 0; i < 60 && !host.Apps.Ready; i++) await Task.Delay(100);
        w.Width = Settings.Current.Width;
        w.Height = Settings.Current.Height;
        Theme.Apply("dark");
        w.Go(Mode.Root, "");
        await Task.Delay(1500);
        long before = Held();
        List<double> call = [], frame = [], rest = [];
        for (int round = 1; round <= EditRounds; round++)
        {
            var clock = Stopwatch.StartNew();
            w.ToggleHomeEdit();
            call.Add(clock.Elapsed.TotalMilliseconds);
            await w.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);
            frame.Add(clock.Elapsed.TotalMilliseconds);
            await w.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.SystemIdle);
            rest.Add(clock.Elapsed.TotalMilliseconds);
            await Task.Delay(1200);
            long open = Held();
            w.ToggleHomeEdit();
            await Task.Delay(700);
            log.AppendLine(string.Create(CultureInfo.InvariantCulture, $"round {round}: call {call[^1]:0.0} ms, frame {frame[^1]:0.0} ms, rest {rest[^1]:0.0} ms, private {before} -> {open} MB edited -> {Held()} MB ended"));
        }
        static double Middle(List<double> of) => of.Skip(1).Order().ElementAt((of.Count - 1) / 2); // the first one is the JIT's
        log.AppendLine(string.Create(CultureInfo.InvariantCulture, $"median of rounds 2 to {EditRounds}: call {Middle(call):0.0} ms, frame {Middle(frame):0.0} ms, rest {Middle(rest):0.0} ms"));
        await File.WriteAllTextAsync(Path.Combine(dir, "homeedit-cost.txt"), log.ToString());
    }
}
