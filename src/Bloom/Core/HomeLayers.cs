using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Core;

/// A stack keeps one position but several complete blocks. The visible one may be temporarily empty:
/// show the next one without changing which one the user chose.
internal static class HomeLayers
{
    public static IReadOnlyList<HomeWidget> Of(string key)
    {
        var all = Home.Order();
        if (all.Find(w => w.Identity == key) is not { } current) return [];
        return current.In is { } id ? all.FindAll(w => w.On && w.In == id) : [current];
    }

    public static List<HomeWidget> Showing(List<HomeWidget> blocks, Func<string, bool> present)
    {
        if (!blocks.Exists(w => w.In is not null)) return blocks;
        HashSet<string> seen = [];
        List<HomeWidget> list = [];
        foreach (var w in blocks)
        {
            if (w.In is not { } id) list.Add(w);
            else if (seen.Add(id))
            {
                var members = blocks.Where(b => b.In == id && present(b.Identity)).ToArray();
                list.Add(members.FirstOrDefault(b => b.Shown) ?? members.FirstOrDefault() ?? w);
            }
        }
        return list;
    }

    public static void Turn(string key)
    {
        foreach (var member in Of(key)) member.Shown = member.Identity == key;
        Home.Save();
    }

    public static void On(string over, string under)
    {
        var below = Of(under);
        if (below.Count == 0) return;
        var at = below[0];
        string id = at.In ?? Guid.NewGuid().ToString("N");
        foreach (var w in below.Concat(Of(over)))
        {
            (w.In, w.Shown) = (id, w.Identity == over);
            (w.X, w.W, w.H, w.Own, w.Column, w.Span) = (at.X, at.W, at.H, at.Own, at.Column, at.Span);
        }
        Home.Save();
    }

    public static void Out(string key)
    {
        var members = Of(key);
        if (members.Count < 2) return;
        foreach (var w in members)
        {
            // The departing face needs its own place. The others still occupy the saved one.
            if (w.Identity == key) HomePrecision.Unmark(w);
            if (members.Count == 2 || w.Identity == key) (w.In, w.Shown) = (null, false);
        }
        if (members.Count > 2 && !members.Any(w => w.Shown)) members.First(w => w.Identity != key).Shown = true;
    }
}
