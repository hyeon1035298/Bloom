using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using static Bloom.Native.WinRt;

namespace Bloom.Native;

/// What a device wants from the user before it is paired.
internal enum BluetoothQuestion
{
    /// Pair with it? Most headphones and mice ask no more than this.
    Confirm,
    /// The same number is on the device: are they alike?
    SameNumber,
    /// The number is to be typed on the device, a keyboard mostly. It is answered with yes at once and stays shown.
    TypeOnDevice,
    /// The device shows a number, or has one in its papers.
    EnterPin,
}

/// The user's answer: no, yes, or yes with the PIN they typed.
internal readonly record struct BluetoothAnswer(bool Yes, string? Pin = null);

/// How a pairing ended.
internal enum BluetoothPairEnd
{
    Paired,
    /// The user said no, here or on the device.
    Refused,
    /// The device is off, out of reach or not in pairing mode any more.
    NoAnswer,
    /// The PIN was wrong or the numbers were not alike.
    WrongPin,
    Failed,
    /// It was called off too late, and could not be undone: the device is paired.
    NotUndone,
}

/// Pairing one device a search found, which the user can call off, and removing a paired one.
internal sealed unsafe class BluetoothPairing
{
    /// One that is called off is undone before the same device is paired anew.
    private static readonly Lock one = new();
    /// Past what a device waits for its user.
    private const int LongestMs = 120000;

    private static readonly Guid IID_IDeviceInformation2 = new("f156a638-7997-48d9-a10c-269d46533f48"), IID_IDeviceInformationPairing2 = new("f68612fd-0aee-4328-85cc-1c742bb1790d");
    // TypedEventHandler<DeviceInformationCustomPairing, DevicePairingRequestedEventArgs>
    private static readonly Guid PairingRequested = new("fa65231f-4178-5de1-b2cc-03e22d7702b4");

    private const int Undecided = 0, IsDone = 1, IsOff = 2;
    private int state;

    /// The user does not want it any more. False: the device is paired already, and Remove undoes that. What comes first
    /// counts, that it is done or that it is called off.
    public bool CallOff() => Interlocked.CompareExchange(ref state, IsOff, Undecided) != IsDone;

    public bool IsCalledOff => Volatile.Read(ref state) == IsOff;

    /// The device is paired. False: it is not to stay so.
    internal bool Done() => Interlocked.CompareExchange(ref state, IsDone, Undecided) != IsOff;

    /// Blocks until the device is paired or not, the user's answer included: `ask` runs on a thread of Windows' and may wait
    /// for them, but the device gives up after some 30 seconds. Its second word is the number of SameNumber and TypeOnDevice.
    ///
    /// Windows does not stop halfway: one that is called off goes on to its end and is undone there. What was paired before
    /// stays so.
    public BluetoothPairEnd Run(string id, Func<BluetoothQuestion, string, BluetoothAnswer> ask)
    {
        lock (one)
        {
            if (IsCalledOff) return BluetoothPairEnd.Refused;
            var held = new List<IntPtr>();
            try
            {
                IntPtr info = BluetoothDevices.Side(id, held);
                var before = Others(info);
                IntPtr custom = Keep(held, Call(PairingOf(info, held), First + 1)); // get_Custom
                int status;
                using (new WinRtSubscription(custom, First + 3, First + 4, PairingRequested, (_, request) => Answer(request, ask)))
                {
                    const int AllKinds = ConfirmOnly | DisplayPin | ProvidePin | ConfirmPinMatch;
                    IntPtr operation;
                    Check(((delegate* unmanaged[Stdcall]<IntPtr, int, IntPtr*, int>)Slot(custom, First))(custom, AllKinds, &operation)); // PairAsync
                    status = GetInt(BluetoothDevices.Finish(held, Keep(held, operation), LongestMs), First); // get_Status
                }
                var end = EndOf(status);
                if (status != 0 || Done()) return end;
                return Undo(id, before, Others(info)) ? BluetoothPairEnd.Refused : BluetoothPairEnd.NotUndone;
            }
            catch (Exception e)
            {
                Core.Log.Error("Bluetooth pairing", e);
                return BluetoothPairEnd.Failed;
            }
            finally
            {
                ReleaseAll(held);
            }
        }
    }

    /// Forgets a paired device, both sides of one that has two. Blocks. False: Windows did not.
    public static bool Remove(string id)
    {
        var held = new List<IntPtr>();
        try
        {
            return Undo(id, [], Others(BluetoothDevices.Side(id, held)));
        }
        catch (Exception e)
        {
            Core.Log.Error("Bluetooth remove", e);
            return false;
        }
        finally
        {
            ReleaseAll(held);
        }
    }

    private const int ConfirmOnly = 1, DisplayPin = 2, ProvidePin = 4, ConfirmPinMatch = 8; // DevicePairingKinds

    /// A request (DevicePairingRequestedEventArgs) that nobody accepts is a refusal.
    private static void Answer(IntPtr request, Func<BluetoothQuestion, string, BluetoothAnswer> ask)
    {
        int kind = GetInt(request, First + 1); // get_PairingKind
        string number = kind is ConfirmPinMatch or DisplayPin ? GetString(request, First + 2) : ""; // get_Pin
        var answer = ask(kind switch
        {
            ConfirmPinMatch => BluetoothQuestion.SameNumber,
            DisplayPin => BluetoothQuestion.TypeOnDevice,
            ProvidePin => BluetoothQuestion.EnterPin,
            _ => BluetoothQuestion.Confirm,
        }, number);
        if (!answer.Yes) return;
        if (answer.Pin is null)
        {
            Check(((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(request, First + 3))(request)); // Accept
            return;
        }
        IntPtr pin = HString(answer.Pin);
        try
        {
            Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Slot(request, First + 4))(request, pin)); // AcceptWithPin
        }
        finally
        {
            FreeHString(pin);
        }
    }

    /// From DevicePairingResultStatus.
    internal static BluetoothPairEnd EndOf(int status) => status switch
    {
        0 or 3 /* paired, already */ => BluetoothPairEnd.Paired,
        4 or 14 or 17 /* the device refused, called off, nobody accepted */ => BluetoothPairEnd.Refused,
        1 or 7 /* not in pairing mode, no answer in time */ => BluetoothPairEnd.NoAnswer,
        9 => BluetoothPairEnd.WrongPin,
        _ => BluetoothPairEnd.Failed,
    };

    /// The paired sides of the same device, by their ids. This one may be among them.
    private static List<string> Others(IntPtr info)
    {
        if (BluetoothDevices.Read(info).Device.Container is not { } container) return [];
        var held = new List<IntPtr>();
        try
        {
            return [.. BluetoothDevices.Sides(held).Select(side => BluetoothDevices.Read(side).Device).Where(d => d.Container == container).Select(d => d.Id)];
        }
        finally
        {
            ReleaseAll(held);
        }
    }

    /// The side that was paired, and those Windows paired with it since `before`.
    internal static IEnumerable<string> ToUndo(string id, List<string> before, List<string> now) => now.Where(side => side != id && !before.Contains(side)).Prepend(id);

    /// One that fails keeps none of the others.
    private static bool Undo(string id, List<string> before, List<string> now) => ToUndo(id, before, now).Select(RemoveSide).ToList().TrueForAll(removed => removed);

    private static bool RemoveSide(string id)
    {
        var held = new List<IntPtr>();
        try
        {
            IntPtr operation = Keep(held, Call(PairingOf(BluetoothDevices.Side(id, held), held), First + 3)); // UnpairAsync
            return GetInt(BluetoothDevices.Finish(held, operation), First) is 0 or 1; // get_Status: unpaired, already
        }
        catch (Exception e)
        {
            Core.Log.Error("Bluetooth remove", e);
            return false;
        }
        finally
        {
            ReleaseAll(held);
        }
    }

    /// The device's IDeviceInformationPairing2, held in `held`.
    private static IntPtr PairingOf(IntPtr info, List<IntPtr> held)
    {
        IntPtr pairing = Keep(held, Call(Keep(held, As(info, IID_IDeviceInformation2)), First + 1)); // get_Pairing
        return Keep(held, As(pairing, IID_IDeviceInformationPairing2));
    }
}
