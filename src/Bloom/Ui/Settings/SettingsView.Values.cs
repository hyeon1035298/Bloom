using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.App;

namespace Bloom.Ui;

/// While the lines are collected (SettingsCatalog), what each is set to, in words, for the launcher's preview of a
/// setting. A helper says its value just before it places its line, which takes it (Said).
internal sealed partial class SettingsView
{
    private string? nextValue;

    private void Says(string? value)
    {
        if (collected is not null) nextValue = value;
    }

    private void Says(bool on) => Says(on ? Tr("켜짐", "On") : Tr("꺼짐", "Off"));

    /// The label of the option chosen; nothing when the options are left out while collecting.
    private void Says(IEnumerable<(string value, string label)> options, string value)
    {
        if (collected is not null) Says(options.FirstOrDefault(o => o.value == value).label);
    }

    /// A length of time in the largest unit it divides into, as its field shows it; nothing for none.
    private void Says(int minutes, (string key, string label, int minutes)[] units)
    {
        if (collected is null || minutes <= 0) return;
        var unit = units.Where(u => minutes % u.minutes == 0).MaxBy(u => u.minutes);
        if (unit.minutes > 0) Says(FormattableString.Invariant($"{minutes / unit.minutes} {unit.label}"));
    }

    private void SaysKeys(string combo)
    {
        if (collected is not null) Says(Hotkeys.Label(combo));
    }

    private string? Said()
    {
        string? value = nextValue;
        nextValue = null;
        return value;
    }
}
