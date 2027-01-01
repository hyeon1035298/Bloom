using System;

namespace Bloom.Ui;

/// What is chosen on a job's screen as the ask line shows it: the words on its chip ("L3 파란 아치"), how the AI is told
/// what the user's words are about, and what lets it go (the chip's ✕).
internal sealed record LabChosen(string Label, string About, Action Clear);
