using System;
using System.Collections.Generic;

namespace Bloom.Core;

/// One item taken out of a kept list, and the way back to its place.
internal static class ListUndo
{
    /// `list` is asked again on the way back, since a store read anew has another → puts the item between those it stood
    /// with, unless one like it is there by then; null: there was none.
    public static Action? Take<T>(Func<List<T>> list, Predicate<T> which, Action? changed = null) where T : class
    {
        var items = list();
        int at = items.FindIndex(which);
        if (at < 0) return null;
        T gone = items[at];
        T? before = at > 0 ? items[at - 1] : null, after = at + 1 < items.Count ? items[at + 1] : null;
        items.RemoveAt(at);
        changed?.Invoke();
        return () =>
        {
            var now = list();
            if (now.Exists(which)) return;
            int next = after is null ? -1 : now.IndexOf(after), last = before is null ? -1 : now.IndexOf(before);
            now.Insert(next >= 0 ? next : last >= 0 || before is null ? last + 1 : now.Count, gone);
            changed?.Invoke();
        };
    }
}
