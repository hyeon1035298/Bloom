using System;

namespace Bloom.Ui;

/// The occurrence's local time, including projected repeats. The calendar never parses time out of its label.
internal readonly record struct DayMark(string Label, bool Deadline, bool Hit, DateTime DueAt);
