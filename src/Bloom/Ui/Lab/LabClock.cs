using System;

namespace Bloom.Ui;

/// How the lab writes the time a step has taken.
internal static class LabClock
{
    /// m:ss, the minutes going on past the hour.
    public static string Of(TimeSpan t) => $"{(int)t.TotalMinutes}:{t.Seconds:00}";
}
