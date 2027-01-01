using System;

namespace Bloom.Core;

/// A day that a line names (DayWords.In). `Length` takes in the word for a part of the day that follows it ("금요일 저녁"),
/// `Bare` does not. `Date` is null for a day that no calendar has ("2월 30일").
internal readonly record struct NamedDay(int Index, int Length, int Bare, DateTime? Date, string Part)
{
    /// A word that is mostly something else ("sun", the Christmas of "크리스마스 선물"): a day only right beside the time.
    public bool BesideTimeOnly { get; init; }

    /// "30일" is also a length: a day only in a line that has a time.
    public bool WithTimeOnly { get; init; }

    /// A weekday alone: it is today's while its time is still ahead, then the one a week later.
    public bool Weekly { get; init; }
}
