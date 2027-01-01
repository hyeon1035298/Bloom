using System.Collections.Generic;
using System.Linq;

namespace Bloom.App;

/// The monitors that did not answer when they were asked for their brightness. Each question to such a one takes its time
/// again, and some go black for a moment, so it gets one more, a minute later at the earliest, and is then left alone until
/// the monitors change. One that has answered before may only be waking up and is always asked. Kept for this run only: a
/// verdict that was wrong is gone with the next.
internal sealed class SilentScreens
{
    private const int SecondChanceMs = 60_000;

    private readonly HashSet<string> answered = [];
    private readonly Dictionary<string, (long At, bool GivenUp)> silent = [];

    public bool IsLeftAlone(string id, long now) => silent.TryGetValue(id, out var one) && (one.GivenUp || now - one.At < SecondChanceMs);

    /// `useless`: it did answer, but not with a brightness that can be set, which a second question would not change.
    public void Asked(string id, bool answers, bool useless, long now)
    {
        if (answers)
        {
            answered.Add(id);
            silent.Remove(id);
        }
        else if (!answered.Contains(id)) silent[id] = (now, useless || silent.ContainsKey(id));
    }

    /// The monitors changed: each may be asked once more. The minute stays, as a monitor that went black for the question
    /// is such a change itself.
    public void Changed()
    {
        foreach (string id in silent.Keys.ToList()) silent[id] = (silent[id].At, false);
    }
}
