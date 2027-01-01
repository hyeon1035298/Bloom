using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using static Bloom.Native.WinRt;

namespace Bloom.Native;

/// The paired Bluetooth devices, through Windows.Devices.Enumeration. Searching for new ones is BluetoothSearch, pairing
/// BluetoothPairing, the radio's own switch SystemControl. Connecting a paired device or disconnecting it is nothing Windows
/// offers to apps. All of it blocks.
internal static unsafe class BluetoothDevices
{
    // both kinds of Bluetooth, the classic and the low energy one, by the ids Windows documents for them
    private const string AnyKind = """(System.Devices.Aep.ProtocolId:="{e0cbf06c-cd8b-4647-bb8a-263b43f0f974}" OR System.Devices.Aep.ProtocolId:="{bb7bb05e-5972-42b5-94fc-76eaa7084d49}")""";
    private static readonly Guid LowEnergy = new("bb7bb05e-5972-42b5-94fc-76eaa7084d49");

    private const string Protocol = "System.Devices.Aep.ProtocolId", Connected = "System.Devices.Aep.IsConnected",
        Container = "System.Devices.Aep.ContainerId", Category = "System.Devices.Aep.Category";

    private static readonly Guid IID_IDeviceInformationStatics2 = new("493b4f34-a84f-45fd-9167-15d1cb1bd1f9");
    private static readonly Guid IID_IPropertyValue = new("4bd682dd-7554-40e9-9a9b-82654ede7e62");
    private const int AssociationEndpoint = 5; // DeviceInformationKind
    private const int WaitMs = 10000;

    /// The connected ones first. A device's level is only there while it is connected.
    public static List<BluetoothDevice> Paired()
    {
        var held = new List<IntPtr>();
        try
        {
            var levels = BluetoothBattery.Levels();
            var sides = new List<BluetoothDevice>();
            foreach (IntPtr info in Sides(held))
            {
                var side = Read(info).Device;
                bool told = side is { Connected: true, Container: { } container } && levels.ContainsKey(container);
                sides.Add(told ? side with { Battery = levels[side.Container!.Value] } : side);
            }
            return BluetoothDevice.OneEach(sides);
        }
        finally
        {
            ReleaseAll(held);
        }
    }

    /// Tells, on threads of Windows', when a device was paired or removed, connected or disconnected. A battery's new level is
    /// not told: read it again while the devices are shown.
    public static IDisposable Watch(Action changed) => new BluetoothWatcher(paired: true, _ => changed(), _ => changed(), _ => changed());

    /// All that is paired, a device of both kinds twice (DeviceInformation, held in `held`).
    internal static List<IntPtr> Sides(List<IntPtr> held)
    {
        IntPtr found = Finish(held, Ask(held, Filter(paired: true), First + 2)); // FindAllAsync
        var sides = Items(found);
        foreach (IntPtr side in sides) Keep(held, side);
        return sides;
    }

    /// One side of a device by its id (DeviceInformation, held in `held`).
    internal static IntPtr Side(string id, List<IntPtr> held) => Finish(held, Ask(held, id, First + 1)); // CreateFromIdAsync

    /// A DeviceWatcher over the paired devices or those that can be paired, held in `held`.
    internal static IntPtr Watcher(bool paired, List<IntPtr> held) => Ask(held, Filter(paired), First + 3); // CreateWatcher

    internal static string Filter(bool paired) => $"{AnyKind} AND System.Devices.Aep.IsPaired:=System.StructuredQueryType.Boolean#{(paired ? "True" : "False")}";

    /// The three methods of DeviceInformation's statics alike: what to look for, the properties to read with it, the kind.
    private static IntPtr Ask(List<IntPtr> held, string what, int slot)
    {
        KeepMta();
        IntPtr statics = Keep(held, Factory("Windows.Devices.Enumeration.DeviceInformation", IID_IDeviceInformationStatics2));
        IntPtr properties = Keep(held, new WinRtStrings(Protocol, Connected, Container, Category).Pointer());
        IntPtr text = HString(what), result;
        try
        {
            Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, int, IntPtr*, int>)Slot(statics, slot))(statics, text, properties, AssociationEndpoint, &result));
        }
        finally
        {
            FreeHString(text);
        }
        return Keep(held, result);
    }

    internal static IntPtr Finish(List<IntPtr> held, IntPtr operation, int waitMs = WaitMs)
    {
        if (!Await(operation, waitMs)) throw new TimeoutException("Windows did not answer about a Bluetooth device");
        return Keep(held, Results(operation));
    }

    /// What Windows knows of one side (DeviceInformation), and whether it is the classic one. Its battery is not among it.
    internal static (BluetoothDevice Device, bool Classic) Read(IntPtr info)
    {
        var held = new List<IntPtr>();
        try
        {
            IntPtr properties = Keep(held, Call(info, First + 5)); // get_Properties
            IntPtr connected = Property(properties, Connected, held), container = Property(properties, Container, held), protocol = Property(properties, Protocol, held);
            Guid? id = container == IntPtr.Zero ? null : GetGuid(container, First + 14);
            var device = new BluetoothDevice(GetString(info, First), id == Guid.Empty ? null : id, GetString(info, First + 1), FirstWord(Property(properties, Category, held)),
                connected != IntPtr.Zero && GetBool(connected, First + 12));
            return (device, protocol == IntPtr.Zero || GetGuid(protocol, First + 14) != LowEnergy);
        }
        finally
        {
            ReleaseAll(held);
        }
    }

    /// A property as an IPropertyValue, zero where the device has none of that name.
    private static IntPtr Property(IntPtr properties, string name, List<IntPtr> held)
    {
        IntPtr text = HString(name), value = IntPtr.Zero;
        try
        {
            int answer = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)Slot(properties, First))(properties, text, &value); // Lookup
            return answer < 0 || value == IntPtr.Zero ? IntPtr.Zero : Keep(held, As(Keep(held, value), IID_IPropertyValue));
        }
        finally
        {
            FreeHString(text);
        }
    }

    /// The first of a list of words, "" where the property is not one.
    private static string FirstWord(IntPtr value)
    {
        if (value == IntPtr.Zero) return "";
        uint count;
        IntPtr* words;
        if (((delegate* unmanaged[Stdcall]<IntPtr, uint*, IntPtr**, int>)Slot(value, First + 31))(value, &count, &words) < 0) return ""; // GetStringArray
        string first = count > 0 ? Text(words[0]) : "";
        for (uint i = 0; i < count; i++) FreeHString(words[i]);
        Marshal.FreeCoTaskMem((IntPtr)words);
        return first;
    }
}
