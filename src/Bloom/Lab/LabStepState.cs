using System;

namespace Bloom.Lab;

/// A running step as LabStep.Read finds it: the thinking and text that came after what was already shown, the status
/// line, when output last came (UTC, null: none yet) and a number that changes with every piece.
internal readonly record struct LabStepState(string Thinking, string Text, string? Status, DateTime? LastOutput, int Version);
