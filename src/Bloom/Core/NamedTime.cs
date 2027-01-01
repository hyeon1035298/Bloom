namespace Bloom.Core;

/// A time of day that a line names (ClockWords.In): its letters, the hour and minute as written, and the word that says
/// which half or part of the day is meant ("오후", "저녁", "pm"; empty when none does).
internal readonly record struct NamedTime(int Index, int Length, int Hour, int Minute, string Part)
{
    /// Written with a colon ("9:30").
    public bool Colon { get; init; }

    /// "03:30": the hour of a 24-hour clock.
    public bool LeadingZero { get; init; }

    /// "13pm", "오전 3pm": no clock shows it.
    public bool Impossible { get; init; }

    public bool Holds(int index) => index >= Index && index < Index + Length;
}
