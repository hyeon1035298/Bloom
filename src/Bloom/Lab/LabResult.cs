namespace Bloom.Lab;

/// One file a session made. `Path` is relative to the session folder.
internal sealed record LabResult(string Name, string Path, int Round, string? Note);
