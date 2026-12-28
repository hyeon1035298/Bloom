using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Core;
using Bloom.Native;

namespace Bloom.Search;

/// The files last opened in one app: those of its jump list. Where Windows keeps none for it there are none, for of the
/// recent files (RecentFiles) nothing says which app opened them. Read off the UI thread and kept a while, for the same
/// app is come back to as one goes through the results.
internal static class AppRecents
{
    /// A file and when it was opened; null where only the jump list has it, which says no time.
    public sealed record Opened(string Path, DateTime? At);

    /// How many are read, a few more than shown: some may be hidden from the results.
    private const int Read = 8;
    private const long KeptMs = 20_000;

    private static readonly Dictionary<string, (long Until, Task<List<Opened>> Files)> known = []; // on the UI thread
    private static Func<AppEntry, List<Opened>>? madeUp;

    /// Those of `app` that are at hand, the latest first; null: they have to be read (Of). Asked on the UI thread.
    public static List<Opened>? Known(AppEntry app)
    {
        if (madeUp is not null) return madeUp(app);
        if (Demo.On) return []; // recording mode: no files of this PC
        return known.TryGetValue(app.Id, out var kept) && Environment.TickCount64 < kept.Until && kept.Files.IsCompletedSuccessfully ? kept.Files.Result : null;
    }

    /// Those of `app`, whose jump list Windows keeps under one of `ids` or under the name it makes for the program.
    public static Task<List<Opened>> Of(AppEntry app, params string?[] ids)
    {
        if (Known(app) is { } at) return Task.FromResult(at);
        long now = Environment.TickCount64;
        if (known.TryGetValue(app.Id, out var kept) && now < kept.Until) return kept.Files; // being read
        foreach (string old in known.Where(k => now >= k.Value.Until).Select(k => k.Key).ToList()) known.Remove(old);
        var files = OnSta(() => Find(app, ids));
        known[app.Id] = (now + KeptMs, files);
        return files;
    }

    /// QA pictures and tests: made-up files; null gives the PC's own back.
    public static void SetForQa(Func<AppEntry, List<Opened>>? files) => madeUp = files;

    private static List<Opened> Find(AppEntry app, string?[] ids)
    {
        // one of several apps of the same program, with no name of its own: what the program opened may be another's
        string? made = app.Arguments is null && AppWindows.ProgramOf(app) is { } program ? AppIds.Made(program) : null;
        foreach (string id in ids.Append(made).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var files = AppDocuments.Recent(id, Read).Where(Here).ToList();
            if (files.Count == 0) continue;
            var when = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in RecentFiles.Refresh().GetAwaiter().GetResult()) when.TryAdd(f.Path, f.Opened);
            return files.ConvertAll(p => new Opened(p, when.TryGetValue(p, out var at) ? at : null));
        }
        return [];
    }

    /// Whether Windows opens files of this kind with `program`.
    public static bool OpensKind(string program, string ext) => string.Equals(Win32.AssocExecutable(ext), program, StringComparison.OrdinalIgnoreCase);

    /// A file that is there; one on the network could take a while to say.
    private static bool Here(string path) => !path.StartsWith(@"\\", StringComparison.Ordinal) && File.Exists(path);

    private static Task<List<Opened>> OnSta(Func<List<Opened>> read)
    {
        var done = new TaskCompletionSource<List<Opened>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                done.SetResult(read());
            }
            catch (Exception e)
            {
                Log.Error("app recents", e);
                done.SetResult([]);
            }
        })
        {
            IsBackground = true,
            Name = "app recents",
            Priority = ThreadPriority.BelowNormal,
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }
}
