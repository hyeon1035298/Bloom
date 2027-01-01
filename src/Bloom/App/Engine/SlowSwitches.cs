using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Bloom.App;

/// The switches of the launcher's rows that Windows takes long for, a radio some seconds: each shows where it was pressed
/// to while it is on its way there. The UI thread's.
internal sealed class SlowSwitches
{
    private readonly Dictionary<string, bool> asked = [];

    /// Where the switch goes; null: it is not on its way.
    public bool? Of(string id) => asked.TryGetValue(id, out bool on) ? on : null;

    /// Turns the switch with `set`, one press at a time: pressed again meanwhile, it goes on to where it was pressed last.
    /// `shown` is called once that can be drawn. What came of it is told to the press that began it, null to the others.
    public async Task<(bool Done, bool On)?> Turn(string id, bool on, Func<bool, Task<bool>> set, Action shown)
    {
        bool isOnItsWay = asked.ContainsKey(id);
        asked[id] = on;
        shown();
        if (isOnItsWay) return null;
        bool to, done;
        do
        {
            to = asked[id];
            done = await set(to);
        }
        while (asked[id] != to);
        asked.Remove(id);
        return (done, to);
    }
}
