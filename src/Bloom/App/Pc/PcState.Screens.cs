using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Native;

namespace Bloom.App;

/// The monitors whose brightness can be set, with PcState.Set(Knob.Of(screen), …).
internal sealed partial class PcState
{
    private IReadOnlyList<PcScreen>? screenList;

    private List<BrightScreen>? open; // the worker's, while they are wanted
    private readonly SilentScreens silent = new(); // the worker's

    /// The milliseconds SilentScreens counts by; a test has its own.
    internal Func<long> Clock { get; init; } = () => Environment.TickCount64;

    /// The primary one first, then from left to right. Each comes as soon as it answers, which can take long; one that does
    /// not answer is left out.
    public IReadOnlyList<PcScreen>? Screens => screenList;

    private void BeginScreens(PcHold hold)
    {
        hold.Keep(() => pc.WatchScreens(() => Again(hold, ScreensChanged), percent => Tell(hold, () =>
            Put(ref screenList, screenList?.Select(s => s.BuiltIn && !slides.IsBusy(Knob.Of(s)) ? s with { Percent = percent } : s).ToList()))));
        ReadScreens(hold);
    }

    private void ScreensChanged(PcHold hold)
    {
        silent.Changed();
        ReadScreens(hold);
    }

    private void ReadScreens(PcHold hold)
    {
        CloseScreens();
        open = pc.OpenScreens();
        var there = new List<string>();
        foreach (var screen in open)
        {
            if (hold.Ended) return;
            if (silent.IsLeftAlone(screen.Id, Clock())) continue;
            int? read = screen.Read();
            silent.Asked(screen.Id, read is not null, screen.IsUseless, Clock());
            if (read is not { } percent) continue;
            there.Add(screen.Id);
            var found = new PcScreen(screen.Id, screen.Name, screen.BuiltIn, screen.Primary, percent);
            Tell(hold, () => Found(found));
        }
        Tell(hold, () => Put(ref screenList, screenList?.Where(s => there.Contains(s.Id)).OrderBy(s => there.IndexOf(s.Id)).ToList() ?? []));
    }

    private void Found(PcScreen screen)
    {
        var known = screenList?.ToList() ?? [];
        int at = known.FindIndex(s => s.Id == screen.Id);
        if (at < 0) known.Add(screen);
        else known[at] = slides.IsBusy(Knob.Of(screen)) ? screen with { Percent = known[at].Percent } : screen;
        Put(ref screenList, known);
    }

    /// A typed level names the primary monitor, never a different screen if that one does not answer.
    public void SetPrimaryBrightness(int percent, Action<bool> finished) => screens.Do(() =>
    {
        bool done = Try(() => SetScreen(null, percent), false);
        Tell(null, () =>
        {
            Again(PcWant.Screens, ReadScreens);
            finished(done);
        });
    });

    /// On the worker's thread. A slider's last value can come after the screen it was on is gone.
    private bool SetScreen(string? id, int percent)
    {
        bool forThis = open is null;
        open ??= pc.OpenScreens();
        try
        {
            return open.Find(s => id is null ? s.Primary : s.Id == id)?.Set(percent) == true;
        }
        finally
        {
            if (forThis) CloseScreens();
        }
    }

    private void CloseScreens()
    {
        open?.ForEach(s => s.Dispose());
        open = null;
    }
}
