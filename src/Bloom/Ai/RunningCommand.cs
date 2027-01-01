using System;

namespace Bloom.Ai;

/// A command a T3 thread runs now. `Began` (UTC): when it started; null when Bloom came to it later and cannot tell.
internal sealed record RunningCommand(string Id, string Line, DateTime? Began);
