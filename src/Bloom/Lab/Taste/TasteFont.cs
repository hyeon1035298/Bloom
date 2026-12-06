using System.Collections.Generic;

namespace Bloom.Lab;

/// A font family of the taste, what it is used for and the weights in use (ascending).
internal sealed record TasteFont(string Family, string Use, IReadOnlyList<int> Weights);
