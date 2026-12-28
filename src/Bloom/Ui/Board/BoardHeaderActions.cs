using System;

namespace Bloom.Ui.Board;

/// What the head of a board asks of the window and the view it stands over.
internal sealed record BoardHeaderActions(Action NewBoard, Action Export, Action Import, Action OpenFolder, Action FitView, Action<double> ZoomTo);
