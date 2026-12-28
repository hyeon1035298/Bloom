namespace Bloom.Ui;

/// One thing on a day of the calendar or the home's week: its words, whether it is a reminder (else a timer), and
/// whether the search typed matches it.
internal readonly record struct DayMark(string Label, bool Deadline, bool Hit);
