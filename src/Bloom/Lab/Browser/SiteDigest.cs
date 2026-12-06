using System.Collections.Generic;

namespace Bloom.Lab;

/// A first-screen action shot at rest and hovered, with the transition it declares.
internal sealed record HoverShot(string Rest, string Hover, string Label, string Transition);

/// What measuring a site left in its folder: the desktop slices (1440 wide), the phone screens (390 wide), the hover
/// states, the digest as JSON and as text, and a note when a consent banner was dealt with.
internal sealed record SiteDigest(
    string Url,
    int PageHeight,
    IReadOnlyList<string> Desktop,
    IReadOnlyList<string> Phone,
    IReadOnlyList<HoverShot> Hovers,
    string JsonPath,
    string MarkdownPath,
    string Text,
    string? Consent);
