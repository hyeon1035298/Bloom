using System;
using Bloom.Lab;

namespace Bloom.Board.App;

/// A lab session as the board's pickers list it.
internal sealed record BoardLabSessionInfo(string Id, LabKind Kind, string Title, DateTime Created, string Status, int ResultCount);
