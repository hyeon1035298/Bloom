using System;

namespace Bloom.Ui;

/// The row of the system view the pointer pressed last, and how what it turns stood then. The view is drawn anew once that
/// has changed: the new row can so show the change instead of only its end.
internal static class JustPressed
{
    /// How long a radio or a sound device may take to change, in ms.
    private const long Recent = 3000;

    private static (string Id, bool State, long At)? last;

    public static void Watch(Row row, string id, bool state) =>
        row.PreviewMouseLeftButtonUp += (_, _) => last = (id, state, Environment.TickCount64);

    /// Whether `id` stands at `state` now because it was just pressed; true once for each press.
    public static bool Turned(string id, bool state)
    {
        if (last is not { } press || press.Id != id || press.State == state) return false;
        last = null;
        return Environment.TickCount64 - press.At < Recent;
    }
}
