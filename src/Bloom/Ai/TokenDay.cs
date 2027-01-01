using System;

namespace Bloom.Ai;

/// For QA bars only, -1 means a partial cost whose unknown token count is not broken down by day.
internal readonly record struct TokenDay(DateTime Date, long Tokens, double Cost, long Unpriced);
