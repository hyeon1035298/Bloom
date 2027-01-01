using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Native;

namespace Bloom.App;

/// One line of the mixer: a program with all its processes, or the system's own sounds. `Name`: "" where Windows knows
/// none. `Exe`: the file its icon is of (Ui\Icons). `Ids`: its entries in Windows' mixer.
internal sealed record MixerApp(string Key, string Name, string? Exe, bool SystemSounds, double Percent, bool Muted, IReadOnlyList<string> Ids)
{
    /// In the order Windows has them, the system's own sounds last. A program is as loud as its loudest entry, and muted
    /// when all of them are.
    public static List<MixerApp> Of(IEnumerable<SoundSession> sessions) =>
    [
        .. sessions.GroupBy(s => s.SystemSounds ? "system" : s.Exe?.ToLowerInvariant() ?? s.Id)
            .Select(g => new MixerApp(g.Key, g.First().Name, g.First().Exe, g.First().SystemSounds, g.Max(s => s.Percent), g.All(s => s.Muted), [.. g.Select(s => s.Id)]))
            .OrderBy(a => a.SystemSounds),
    ];

    public bool Equals(MixerApp? other) =>
        other is not null && (Key, Name, Exe, SystemSounds, Percent, Muted) == (other.Key, other.Name, other.Exe, other.SystemSounds, other.Percent, other.Muted) && Ids.SequenceEqual(other.Ids);

    public override int GetHashCode() => HashCode.Combine(Key, Percent, Muted);
}
