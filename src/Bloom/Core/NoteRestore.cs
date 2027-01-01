using System.Collections.Generic;

namespace Bloom.Core;

/// The exact result shown before restoring notes. The join leaves a kept Note in place, including
/// its local timestamps, even if the backup dates the same text and pin differently.
internal sealed class NoteRestore
{
    internal string? Source { get; }
    internal Notes Result { get; }
    internal List<(Note Before, Note After)> Replaced { get; } = [];
    internal List<Note> Added { get; } = [];
    internal List<Note> Kept { get; } = [];
    internal bool Changes => Replaced.Count + Added.Count > 0;

    internal NoteRestore(string? source, Note[] before, Notes result)
    {
        Source = source;
        Result = result;
        for (int i = 0; i < result.Items.Count; i++)
        {
            var after = result.Items[i];
            if (i >= before.Length) Added.Add(after);
            else if (before[i] == after) Kept.Add(after);
            else Replaced.Add((before[i], after));
        }
    }
}
