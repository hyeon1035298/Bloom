using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Native;

namespace Bloom.App;

/// The Bluetooth: the paired devices, new ones in reach, and pairing one of them. Windows lets no app connect a paired
/// device or disconnect it: that is WindowsPage.Bluetooth.
internal sealed partial class PcState
{
    /// A battery's level is not announced.
    private const int BluetoothMs = 60_000;
    /// A search takes the radio's time.
    private const int SearchMs = 30_000;

    private RadioState? bluetoothRadio;
    private IReadOnlyList<BluetoothDevice>? pairedDevices;
    private IReadOnlyList<BluetoothDevice>? foundDevices;
    private bool searching;
    private PcPairing? pairing;
    private PairingRun? pairingRun;

    private IDisposable? search; // the worker's

    public RadioStands BluetoothStands => RadioStandsExtensions.Of(bluetoothRadio);

    /// The connected ones first; empty while the Bluetooth is off.
    public IReadOnlyList<BluetoothDevice>? PairedDevices => pairedDevices;

    /// The devices in pairing mode, in the order they were heard. They stay when the search is over.
    public IReadOnlyList<BluetoothDevice> FoundDevices => foundDevices?.Where(f => pairedDevices?.Any(p => p.Is(f)) != true).ToList() ?? [];

    public bool Searching => searching;

    /// The device that is being paired, or was not.
    public PcPairing? Pairing => pairing;

    public void SetBluetooth(bool on)
    {
        Put(ref bluetoothRadio, on ? RadioState.On : RadioState.Off);
        Ask(bluetooth, () => Unless(pc.SetRadio(SystemControl.Bluetooth, on).GetAwaiter().GetResult()), () => Again(PcWant.Bluetooth, ReadBluetooth));
    }

    /// Searches anew, for half a minute. PcWant.Search begins with it.
    public void Search()
    {
        if (!holds.ContainsKey(PcWant.Search)) return;
        Put(ref foundDevices, []);
        Put(ref searching, true);
        Again(PcWant.Search, SearchNow);
    }

    /// Pairs a device that was found, one at a time: Pairing follows it with what the device asks, and a message ends it.
    /// The search rests meanwhile.
    public void Pair(BluetoothDevice device)
    {
        if (pairing is { Step: not PcPairStep.Failed }) return;
        var mine = pairingRun = new PairingRun();
        Put(ref pairing, new PcPairing(device, PcPairStep.Working));
        Again(PcWant.Search, EndSearch);
        Apart(() => pc.Pair(mine.Attempt, device.Id, (question, number) => AskUser(mine, question, number)), BluetoothPairEnd.Failed, end => Paired(mine, device, end));
    }

    /// The user's answer to PcPairStep.SameNumber or EnterPin; a PIN of nothing is none.
    public void Answer(bool yes, string pin = "")
    {
        if (pairing is not { Step: PcPairStep.SameNumber or PcPairStep.EnterPin } asks) return;
        if (!yes)
        {
            CancelPairing();
            return;
        }
        bool typed = asks.Step == PcPairStep.EnterPin;
        if (typed && string.IsNullOrWhiteSpace(pin)) return;
        Put(ref pairing, asks with { Step = PcPairStep.Working, Number = "" });
        pairingRun?.Answer(new BluetoothAnswer(true, typed ? pin.Trim() : null));
    }

    /// Stops pairing, or puts away what came of it. A device that is paired already is removed again.
    public void CancelPairing()
    {
        if (pairing is not { } was) return;
        var mine = pairingRun;
        pairingRun = null;
        Put(ref pairing, null);
        if (mine?.CallOff() == false) RemoveDevice(was.Device);
        Search();
    }

    /// Forgets a paired device.
    public void RemoveDevice(BluetoothDevice device) => Ask(bluetooth, () => Unless(pc.RemoveDevice(device.Id)), () => Again(PcWant.Bluetooth, ReadBluetooth));

    /// One try, and the question its device waits with.
    private sealed class PairingRun
    {
        private TaskCompletionSource<BluetoothAnswer>? asked;

        public BluetoothPairing Attempt { get; } = new();

        /// Begins to wait for the user's answer, which is a no once the try is over.
        public Task<BluetoothAnswer> Ask()
        {
            var question = new TaskCompletionSource<BluetoothAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
            Interlocked.Exchange(ref asked, question); // seen by CallOff before this looks for one
            if (Attempt.IsCalledOff) question.TrySetResult(default);
            return question.Task;
        }

        public void Answer(BluetoothAnswer answer) => Volatile.Read(ref asked)?.TrySetResult(answer);

        /// False: the device is paired already.
        public bool CallOff()
        {
            bool off = Attempt.CallOff();
            Answer(default);
            return off;
        }
    }

    /// On a thread of Windows'. A press began the pairing and has said yes already, and a number to type on the device only
    /// has to stay in sight: these need nobody.
    private BluetoothAnswer AskUser(PairingRun mine, BluetoothQuestion question, string number)
    {
        var yes = new BluetoothAnswer(true);
        if (question == BluetoothQuestion.Confirm) return yes;
        // Before the question is in sight, or an answer that comes at once is lost.
        var answer = question == BluetoothQuestion.TypeOnDevice ? Task.FromResult(yes) : mine.Ask();
        Tell(null, () =>
        {
            if (pairingRun != mine || pairing is not { } now) return;
            var step = question switch
            {
                BluetoothQuestion.SameNumber => PcPairStep.SameNumber,
                BluetoothQuestion.TypeOnDevice => PcPairStep.TypeOnDevice,
                _ => PcPairStep.EnterPin,
            };
            var asks = now with { Step = step, Number = number };
            Put(ref pairing, asks);
            Say(PcMessageKind.Question, asks.Words, now.Device.Name);
        });
        return answer.GetAwaiter().GetResult();
    }

    private void Paired(PairingRun mine, BluetoothDevice device, BluetoothPairEnd end)
    {
        mine.Answer(default); // Windows can give up while the user is still asked
        Again(PcWant.Bluetooth, ReadBluetooth);
        if (pairingRun != mine)
        {
            if (end == BluetoothPairEnd.NotUndone) Say(PcMessageKind.NotChanged, NotChanged);
            return;
        }
        pairingRun = null;
        if (end == BluetoothPairEnd.Paired)
        {
            Put(ref pairing, null);
            Say(PcMessageKind.Paired, Tr("연결됨", "Connected"), device.Name);
            Search();
            return;
        }
        var failed = new PcPairing(device, PcPairStep.Failed, End: end);
        Put(ref pairing, failed);
        Say(PcMessageKind.NotPaired, failed.Words, device.Name);
    }

    // ── the worker's ────────────────────────────────────────────────────────────────────────────
    private void BeginBluetooth(PcHold hold)
    {
        hold.Keep(() => pc.WatchRadio(SystemControl.Bluetooth, () => Again(hold, ReadBluetooth)));
        hold.Keep(() => pc.WatchBluetooth(() => Again(hold, ReadBluetooth)));
        ReadBluetooth(hold);
        bluetooth.Every(hold, ReadBluetooth, BluetoothMs);
    }

    private void ReadBluetooth(PcHold hold)
    {
        var radio = Try(() => pc.RadioStands(SystemControl.Bluetooth), RadioState.Missing);
        Tell(hold, () => Put(ref bluetoothRadio, radio));
        var devices = radio == RadioState.On ? Try(pc.PairedDevices, []) : [];
        Tell(hold, () => Put(ref pairedDevices, devices));
    }

    private void SearchNow(PcHold hold)
    {
        StopSearch();
        bluetooth.Stop(hold);
        search = pc.SearchBluetooth(found => Tell(hold, () => Put(ref foundDevices, found)));
        bluetooth.Every(hold, EndSearch, Timeout.Infinite, SearchMs);
    }

    private void EndSearch(PcHold hold)
    {
        StopSearch();
        bluetooth.Stop(hold);
        Tell(hold, () => Put(ref searching, false));
    }

    private void StopSearch()
    {
        search?.Dispose();
        search = null;
    }
}
