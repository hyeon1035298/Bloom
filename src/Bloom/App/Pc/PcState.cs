using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Bloom.App;

/// The PC as the system window and the home's system parts show it, one for all of them: what is known of it now, and what
/// is asked of it. It is the UI thread's, and nothing in it waits: Windows is asked on threads of their own, one for each
/// kind of thing (PcWorker), there only while a screen wants something of the kind.
///
/// A screen says what it shows with Want and disposes of what it gets as it closes. What it reads is null, or an unread
/// PcValue, until the PC has answered, and stays from the last time it was wanted until it is read again.
internal sealed partial class PcState
{
    private static PcState? current;

    /// That of PcSwitches.Now.
    public static PcState Now => current is { } state && state.pc == PcSwitches.Now ? state : current = new PcState(PcSwitches.Now, new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));

    private readonly PcSwitches pc;
    private readonly SynchronizationContext ui;
    private readonly int uiThread = Environment.CurrentManagedThreadId;
    private readonly PcWorker sound, wifi, bluetooth, screens, rest;

    /// What is wanted, and what of it the workers have begun: they add and remove it there.
    private readonly Dictionary<PcWant, PcHold> holds = [];
    private readonly ConcurrentDictionary<PcWant, PcHold> begun = [];

    private readonly List<(PcHold? For, Action Tell)> told = []; // under its own lock, with `waking`
    private bool waking;
    private bool changed;
    private readonly List<PcMessage> messages = [];

    internal PcState(PcSwitches pc, SynchronizationContext ui)
    {
        this.pc = pc;
        this.ui = ui;
        PcWorker Worker(string name) => new(name, pc.AtOnce);
        (sound, wifi, bluetooth, screens, rest) = (Worker("sound"), Worker("Wi-Fi"), Worker("Bluetooth"), Worker("screens"), Worker("rest"));
    }

    /// Something shown is another, Level aside. What changes in one go is told once, a moment later.
    public event Action? Changed;

    /// Level is another, some 16 times a second while it is wanted.
    public event Action? LevelChanged;

    /// Something is to be said once. Every screen that listens gets it.
    public event Action<PcMessage>? Said;

    /// Whether anything runs for it.
    internal bool Runs => new[] { sound, wifi, bluetooth, screens, rest }.Any(w => w.Runs);

    // ── what is wanted ──────────────────────────────────────────────────────────────────────────
    /// Keeps these up until the result is disposed of. A screen that shows other things now asks for those first and lets go
    /// of the old ones then: what is in both goes on.
    public IDisposable Want(params IEnumerable<PcWant> wants)
    {
        var mine = wants.SelectMany(WithBase).Distinct().ToList();
        foreach (var want in mine)
        {
            if (!holds.TryGetValue(want, out var hold))
            {
                holds[want] = hold = new PcHold(want);
                var worker = WorkerOf(want);
                worker.Hold();
                worker.Do(() =>
                {
                    if (hold.Ended) return;
                    begun[want] = hold;
                    Begin(hold);
                });
                if (want == PcWant.Search) Search();
            }
            hold.Count++;
        }
        return new Wish(this, mine);
    }

    private sealed class Wish(PcState state, List<PcWant> wants) : IDisposable
    {
        private bool disposed;

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            foreach (var want in wants) state.LetGo(want);
        }
    }

    private void LetGo(PcWant want)
    {
        var hold = holds[want];
        if (--hold.Count > 0) return;
        holds.Remove(want);
        hold.End();
        var worker = WorkerOf(want);
        worker.Do(() =>
        {
            begun.TryRemove(want, out _);
            worker.Stop(hold);
            hold.LetGo();
            End(want);
        });
        worker.Release();
        if (want == PcWant.Networks) Put(ref scanning, false);
        if (want == PcWant.Search) Put(ref searching, false);
        if (want == PcWant.Level) PutLevel(0);
    }

    private static IEnumerable<PcWant> WithBase(PcWant want) => want switch
    {
        PcWant.Mixer or PcWant.Level => [PcWant.Sound, want],
        PcWant.Listen => [PcWant.Sound, PcWant.Level, want],
        PcWant.Networks => [PcWant.Wifi, want],
        PcWant.Search => [PcWant.Bluetooth, want],
        _ => [want],
    };

    private PcWorker WorkerOf(PcWant want) => want switch
    {
        PcWant.Sound or PcWant.Mixer or PcWant.Level or PcWant.Listen => sound,
        PcWant.Wifi or PcWant.Networks => wifi,
        PcWant.Bluetooth or PcWant.Search => bluetooth,
        PcWant.Screens => screens,
        _ => rest,
    };

    /// On the worker's thread, as everything down to `Tell` is.
    private void Begin(PcHold hold)
    {
        switch (hold.Want)
        {
            case PcWant.Sound: BeginSound(hold); break;
            case PcWant.Mixer: ReadMixer(hold); break;
            case PcWant.Level: BeginLevel(hold); break;
            case PcWant.Listen: OpenMeter(); break;
            case PcWant.Wifi: BeginWifi(hold); break;
            case PcWant.Networks: BeginNetworks(hold); break;
            case PcWant.Bluetooth: BeginBluetooth(hold); break;
            case PcWant.Search: break; // Search begins it
            case PcWant.Screens: BeginScreens(hold); break;
            default: BeginRest(hold); break;
        }
    }

    private void End(PcWant want)
    {
        switch (want)
        {
            case PcWant.Sound: CloseSoundWatch(); break;
            case PcWant.Level or PcWant.Listen: OpenMeter(); break;
            case PcWant.Search: StopSearch(); break;
            case PcWant.Screens: CloseScreens(); break;
        }
    }

    /// Reads something again if it is still wanted. News that come faster than they are read are one reading.
    private void Again(PcHold hold, Action<PcHold> read)
    {
        if (!hold.Ask(read)) return;
        WorkerOf(hold.Want).Do(() =>
        {
            hold.Begin(read);
            if (!hold.Ended) read(hold);
        });
    }

    /// The same for whoever wants it now, from the UI thread: after something was changed, whether or not Windows tells.
    private void Again(PcWant want, Action<PcHold> read)
    {
        if (holds.TryGetValue(want, out var hold)) Again(hold, read);
    }

    // ── what is asked of the PC ─────────────────────────────────────────────────────────────────
    /// Has `worker` do it, whether or not anything of its kind is wanted. `act` answers with the words to say where the PC
    /// did not, null where it did; `after` runs on the UI thread then.
    private void Ask(PcWorker worker, Func<string?> act, Action? after = null) => worker.Do(() =>
    {
        string? words = Try(act, NotChanged);
        Tell(null, () =>
        {
            if (words is not null) Say(PcMessageKind.NotChanged, words);
            after?.Invoke();
        });
    });

    private static string? Unless(bool done) => done ? null : NotChanged;

    /// What takes long and waits for the user or a radio has a thread for itself, and goes on to its end even if the screen
    /// that asked for it is gone.
    private void Apart<T>(Func<T> act, T failed, Action<T> then) => Task.Factory.StartNew(() =>
    {
        T end = Try(act, failed);
        Tell(null, () => then(end));
    }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    private static T Try<T>(Func<T> act, T failed)
    {
        try
        {
            return act();
        }
        catch (Exception e)
        {
            Core.Log.Error("PC", e);
            return failed;
        }
    }

    // ── back on the UI thread ───────────────────────────────────────────────────────────────────
    /// From any thread. `hold`: what it was read for, and it counts only while that is wanted.
    private void Tell(PcHold? hold, Action tell)
    {
        if (pc.AtOnce && Environment.CurrentManagedThreadId == uiThread)
        {
            if (hold?.Ended != true) tell();
            return;
        }
        lock (told) told.Add((hold, tell));
        Wake();
    }

    private void Wake()
    {
        lock (told)
        {
            if (waking) return;
            waking = true;
        }
        ui.Post(_ => Hear(), null);
    }

    private void Hear()
    {
        (PcHold? For, Action Tell)[] news;
        lock (told)
        {
            waking = false;
            news = [.. told];
            told.Clear();
        }
        foreach (var (hold, tell) in news)
            if (hold?.Ended != true) tell();
        PcMessage[] said = [.. messages];
        messages.Clear();
        if (changed)
        {
            changed = false;
            Changed?.Invoke();
        }
        foreach (var message in said) Said?.Invoke(message);
    }

    private void Say(PcMessageKind kind, string words, string about = "")
    {
        messages.Add(new PcMessage(kind, words, about));
        Wake();
    }

    private static string NotChanged => Tr("설정을 바꾸지 못했습니다. 다시 시도하세요.", "Could not change the setting. Please try again.");

    /// Puts a new value where the screens read it.
    private void Put<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        changed = true;
        Wake();
    }

    private void Put<T>(ref IReadOnlyList<T>? field, IReadOnlyList<T>? value)
    {
        if (field is null ? value is null : value is not null && field.SequenceEqual(value)) return;
        field = value;
        changed = true;
        Wake();
    }
}
