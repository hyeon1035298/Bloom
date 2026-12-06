using System.Collections.Generic;

namespace Bloom.Lab;

/// What measuring a source left for the AI: a name for it, the pictures to attach with a line saying what each is (same
/// order), and the digest text of a site (empty for a picture or a video).
internal sealed record TasteEvidence(string Label, IReadOnlyList<string> Images, IReadOnlyList<string> Notes, string Digest);
