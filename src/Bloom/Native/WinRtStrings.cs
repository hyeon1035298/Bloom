using System;
using System.Runtime.InteropServices;

namespace Bloom.Native;

/// A list of words as Windows Runtime methods take it (IIterable<String>).
internal sealed class WinRtStrings(params string[] words) : WinRtStrings.IIterable
{
    /// Held for the caller, who releases it.
    public IntPtr Pointer() => Marshal.GetComInterfaceForObject<WinRtStrings, IIterable>(this);

    int IIterable.First(out IIterator iterator)
    {
        iterator = new Iterator(words);
        return 0;
    }

    int IIterable.GetIids(out uint count, out IntPtr ids) => NoIids(out count, out ids);

    int IIterable.GetRuntimeClassName(out IntPtr name) => NoName(out name);

    int IIterable.GetTrustLevel(out int level) => Base(out level);

    // the runtime does not marshal IInspectable itself: its three methods are declared, and say as little as they may
    private static int NoIids(out uint count, out IntPtr ids)
    {
        (count, ids) = (0, IntPtr.Zero);
        return 0;
    }

    private static int NoName(out IntPtr name)
    {
        name = IntPtr.Zero; // the empty HSTRING
        return 0;
    }

    private static int Base(out int level)
    {
        level = 0; // BaseTrust
        return 0;
    }

    private sealed class Iterator(string[] words) : IIterator
    {
        private int at;

        public int GetIids(out uint count, out IntPtr ids) => NoIids(out count, out ids);

        public int GetRuntimeClassName(out IntPtr name) => NoName(out name);

        public int GetTrustLevel(out int level) => Base(out level);

        public int GetCurrent(out IntPtr word)
        {
            word = at < words.Length ? WinRt.HString(words[at]) : IntPtr.Zero;
            return at < words.Length ? 0 : unchecked((int)0x8000000B); // E_BOUNDS
        }

        public int GetHasCurrent(out byte has)
        {
            has = (byte)(at < words.Length ? 1 : 0);
            return 0;
        }

        public int MoveNext(out byte has)
        {
            if (at < words.Length) at++;
            return GetHasCurrent(out has);
        }

        public int GetMany(uint room, IntPtr into, out uint count)
        {
            count = 0;
            for (; count < room && at < words.Length; count++, at++)
                Marshal.WriteIntPtr(into, (int)count * IntPtr.Size, WinRt.HString(words[at]));
            return 0;
        }
    }

    [ComImport, Guid("e2fcc7c1-3bfc-5a0b-b2b0-72e769d1cb7e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IIterable
    {
        [PreserveSig] int GetIids(out uint count, out IntPtr ids);
        [PreserveSig] int GetRuntimeClassName(out IntPtr name);
        [PreserveSig] int GetTrustLevel(out int level);
        [PreserveSig] int First(out IIterator iterator);
    }

    [ComImport, Guid("8c304ebb-6615-50a4-8829-879ecd443236"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IIterator
    {
        [PreserveSig] int GetIids(out uint count, out IntPtr ids);
        [PreserveSig] int GetRuntimeClassName(out IntPtr name);
        [PreserveSig] int GetTrustLevel(out int level);
        [PreserveSig] int GetCurrent(out IntPtr word);
        [PreserveSig] int GetHasCurrent(out byte has);
        [PreserveSig] int MoveNext(out byte has);
        [PreserveSig] int GetMany(uint room, IntPtr into, out uint count);
    }
}
