using System.Windows.Controls;

namespace Bloom.Ui.Board;

/// The board AI's draft cards inside the surface: a visual and logical child between the live card layer and the link
/// layer, moved by the same world transform, holding each draft card where its live card will land (BoardUiPlace). It
/// takes no input. BoardUiDraftCards decides what it holds.
internal sealed class BoardDraftLayer : Panel
{
}
