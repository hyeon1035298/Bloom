using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Bloom.Addons;
using Bloom.Core;

namespace Bloom.Ui;

/// One visit to the add-on pages. Read the hosts together so the list and its sidebar dots need one redraw.
/// Only the dispatcher changes this cache. A new page, switch or notification supersedes a pending read.
internal sealed class AddonPageStatuses
{
    private Dictionary<Addon, (AddonManifest Manifest, AddonStatus Status)> known = [];
    private Task<Dictionary<Addon, (AddonManifest Manifest, AddonStatus Status)>>? reading;
    private bool due = true;

    public void Invalidate(bool clear = false)
    {
        reading = null;
        due = true;
        if (clear) known.Clear();
    }

    public AddonStatus Of(Addon addon, bool offered)
    {
        bool on = addon.On;
        var manifest = addon.Manifest;
        if (!offered || !on || addon.Broken || manifest is null || addon.QaStatus is not null)
            return addon.ReadStatus(offered, on, manifest);
        return known.TryGetValue(addon, out var answer) && answer.Manifest == manifest ? answer.Status : new(AddonState.Checking);
    }

    public Task? Begin(IEnumerable<Addon> addons, bool offered)
    {
        if (!due || !offered) return null;
        due = false;
        var wanted = addons.Select(a => (Addon: a, a.Manifest))
            .Where(a => a.Addon.On && !a.Addon.Broken && a.Manifest is not null && a.Addon.QaStatus is null).ToList();
        if (wanted.Count == 0) return null;
        return reading = Task.Run(() => wanted.ToDictionary(a => a.Addon, a =>
        {
            try { return (a.Manifest!, a.Addon.ReadStatus(offered, true, a.Manifest)); }
            catch (Exception e)
            {
                Log.Error("add-on status", e);
                return (a.Manifest!, new AddonStatus(AddonState.Stopped));
            }
        }));
    }

    public bool Apply(Task completed)
    {
        if (reading != completed || !completed.IsCompletedSuccessfully) return false;
        var next = reading.Result;
        bool changed = next.Count != known.Count || next.Any(p => !known.TryGetValue(p.Key, out var last) || last != p.Value);
        known = next;
        reading = null;
        return changed;
    }
}
