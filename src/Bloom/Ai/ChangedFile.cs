namespace Bloom.Ai;

/// A file a turn changed: its path in the project, and the lines added to it and taken out.
internal sealed record ChangedFile(string Path, int Added, int Removed);
