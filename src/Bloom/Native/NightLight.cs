using System;
using Microsoft.Win32;

namespace Bloom.Native;

/// Windows' night light, read only: there is no function for it, and its state is in an undocumented record the shell keeps
/// for itself. It is turned in Windows' settings.
internal static class NightLight
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\CloudStore\Store\DefaultAccount\Current\default$windows.data.bluelightreduction.bluelightreductionstate";

    /// Null where Windows has no record of it or keeps it in another form.
    public static bool? Read()
    {
        using var k = Registry.CurrentUser.OpenSubKey(Key + @"\windows.data.bluelightreduction.bluelightreductionstate");
        return k?.GetValue("Data") is byte[] record ? IsOn(record) : null;
    }

    /// Null: Windows has no record of it.
    public static IDisposable? Watch(Action changed) => RegistryWatch.Open(Key, changed);

    /// The record is an envelope with the state inside, each beginning with the same mark; before night light was ever used
    /// the envelope is empty. The state's first field is there only while night light is on, the second only when it was
    /// turned by hand and not by its schedule, and the third, the time of that, always.
    internal static bool? IsOn(ReadOnlySpan<byte> record)
    {
        ReadOnlySpan<byte> mark = [0x43, 0x42, 0x01, 0x00], on = [0x10, 0x00], byHand = [0xd0, 0x0a, 0x02], time = [0xc6, 0x14];
        ReadOnlySpan<byte> neverUsed = [0x43, 0x42, 0x01, 0x00, 0x0a, 0x02, 0x01, 0x00, 0x2a, 0x2a, 0x00, 0x00, 0x00];
        if (record.SequenceEqual(neverUsed)) return false;
        if (!record.StartsWith(mark)) return null;
        var envelope = record[mark.Length..];
        int inner = envelope.IndexOf(mark);
        if (inner < 0) return null;
        var state = envelope[(inner + mark.Length)..];
        bool lit = state.StartsWith(on);
        if (lit) state = state[on.Length..];
        if (state.StartsWith(byHand)) state = state[byHand.Length..];
        return state.StartsWith(time) ? lit : null;
    }
}
