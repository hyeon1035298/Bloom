using System;
using System.Collections.Generic;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Bloom.Addons;
using Bloom.Core;

namespace Bloom.Ui;

/// Ctrl+Z on the settings' pages: the last change made here goes back, and its line comes into sight chosen
/// (SettingsHistory). A line that changes a setting makes its setter with Kept, one with several parts wraps the change.
internal sealed partial class SettingsView
{
    internal readonly SettingsHistory History = new(AddonSettingsNow);

    private static IEnumerable<(AddonValues, IEnumerable<string>)> AddonSettingsNow()
    {
        foreach (var a in AddonHub.All)
            if (a.Schema is { } schema && a.Values is { } values) yield return (values, schema.Keys);
    }

    /// The place of the line `line` of the group being built.
    private SettingsHistory.Place Here(string line) => new(pageKey, groupTitle, line);

    /// `set` of the line `line`, which has `value` now: a change by it can be taken back, by `set` with the value from
    /// before. `alone`: each is a step of its own.
    private Action<T> Kept<T>(string line, T value, Action<T> set, bool alone = false)
    {
        var at = Here(line);
        return next =>
        {
            T was = value;
            value = next;
            History.Change(at, () => set(next), () => set(was), alone);
        };
    }

    /// Kept for each chip of a line.
    private List<(string label, bool on, Action<bool> set)> KeptChips(string line, List<(string label, bool on, Action<bool> set)> chips) =>
        chips.ConvertAll(c => (c.label, c.on, Kept(line, c.on, c.set, alone: true)));

    /// Kept for a home block's switch. The home keeps itself (HomeBook): it goes back whole, with the block in the stack it
    /// was taken out of, unless it was edited since; then the block alone is switched.
    private Action<bool> KeptBlock(string line, string key, Action<bool> set)
    {
        var at = Here(line);
        return on =>
        {
            var was = HomeState.Now();
            set(on);
            var now = HomeState.Now();
            History.Did(at, () =>
            {
                if (now.Same(HomeState.Now())) was.PutBack();
                else Home.Switch(key, !on);
            });
        };
    }

    /// False when there is nothing to take back, and in a field on the page, which has an undo of its own.
    internal bool TakeBack()
    {
        if (Keyboard.FocusedElement is TextBoxBase field && IsAncestorOf(field) || History.Undo() is not { } at) return false;
        if (lastFilter.Length > 0 || PageOf(at.Page) == current)
        {
            RebuildInPlace();
            if (Choose(at) || lastFilter.Length == 0) return true;
        }
        Go(at.Page);
        Dispatcher.BeginInvoke(() => Choose(at), DispatcherPriority.ContextIdle); // from the filter the page comes later (GoGroup)
        return true;
    }

    private bool Choose(SettingsHistory.Place at)
    {
        int line = rows.FindIndex(r => r.title == at.Line && (at.Group.Length == 0 || r.group == at.Group));
        if (line >= 0) SelectByKey(line);
        return line >= 0;
    }
}
