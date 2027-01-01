using System;

namespace Bloom.Ai;

/// A conversation the new page offers to go on with: one of Bloom's (`Chat`) or a T3 thread (`Row`). `Words`: what was
/// said in it last, null where Bloom has not read it. `Folder`: the project a T3 thread works in.
internal sealed record ResumeChat(string Key, string Title, string Model, string? Words, bool Waits, bool Works, DateTime Updated, string? Folder)
{
    public ChatThread? Chat { get; init; }

    public T3Row? Row { get; init; }
}
