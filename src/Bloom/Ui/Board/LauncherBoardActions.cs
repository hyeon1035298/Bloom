using System;

namespace Bloom.Ui.Board;

/// What the buttons of the launcher's board view, and a board that goes, ask of the launcher.
internal sealed record LauncherBoardActions(Action Home, Action OpenInWindow, Action TogglePin, Func<bool> Pinned);
