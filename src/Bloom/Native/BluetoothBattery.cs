using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Bloom.Native;

/// How full the Bluetooth devices' batteries are, where Windows' own Bluetooth page finds it: a property of their device
/// nodes, under a key that is not documented.
internal static unsafe class BluetoothBattery
{
    private static readonly PropertyKey Level = new("104ea319-6ee2-4701-bd47-8ddbf425bbe5", 2);
    private static readonly PropertyKey ContainerId = new("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c", 2); // DEVPKEY_Device_ContainerId
    private const int TypeByte = 3, TypeGuid = 13; // DEVPROP_TYPE_BYTE, DEVPROP_TYPE_GUID

    /// The levels Windows last heard, 0 to 100, by the device's container; it keeps that of a device that is gone.
    public static Dictionary<Guid, int> Levels()
    {
        var levels = new Dictionary<Guid, int>();
        foreach (string enumerator in new[] { "BTHENUM", "BTHLE", "BTHLEDEVICE" })
        {
            foreach (uint node in Nodes(enumerator))
            {
                byte level;
                Guid container;
                if (Read(node, Level, TypeByte, &level, sizeof(byte)) && Read(node, ContainerId, TypeGuid, &container, sizeof(Guid)))
                    levels[container] = Math.Min(level, (byte)100);
            }
        }
        return levels;
    }

    private static List<uint> Nodes(string enumerator)
    {
        const uint OfEnumerator = 1, Present = 0x100; // CM_GETIDLIST_FILTER_*
        var nodes = new List<uint>();
        if (CM_Get_Device_ID_List_Size(out uint size, enumerator, OfEnumerator | Present) != 0) return nodes;
        var ids = new char[size];
        if (CM_Get_Device_ID_List(enumerator, ids, size, OfEnumerator | Present) != 0) return nodes;
        foreach (string id in new string(ids).Split('\0', StringSplitOptions.RemoveEmptyEntries))
            if (CM_Locate_DevNode(out uint node, id, 0) == 0) nodes.Add(node);
        return nodes;
    }

    private static bool Read(uint node, PropertyKey key, int type, void* into, int size)
    {
        int read = size;
        return CM_Get_DevNode_Property(node, in key, out int found, into, ref read, 0) == 0 && found == type && read == size;
    }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, EntryPoint = "CM_Get_Device_ID_List_SizeW")] private static extern int CM_Get_Device_ID_List_Size(out uint length, string filter, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, EntryPoint = "CM_Get_Device_ID_ListW")] private static extern int CM_Get_Device_ID_List(string filter, [Out] char[] ids, uint length, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, EntryPoint = "CM_Locate_DevNodeW")] private static extern int CM_Locate_DevNode(out uint node, string id, uint flags);
    [DllImport("cfgmgr32.dll", EntryPoint = "CM_Get_DevNode_PropertyW")] private static extern int CM_Get_DevNode_Property(uint node, in PropertyKey key, out int type, void* value, ref int size, uint flags);
}
