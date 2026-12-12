namespace Bloom.Ui.Board;

/// The draft card layer (BoardDraftLayer) inside the surface: measured, arranged and moved like the live card layer, and
/// the edge markers of drafts out of sight.
internal sealed partial class WpfBoardSurface
{
    private readonly BoardDraftLayer draftLayer = new();

    /// The board AI's draft cards over the live cards; BoardUiDraftCards fills it.
    public BoardDraftLayer DraftLayer => draftLayer;

    private void InitDraftLayer() => AddLogicalChild(draftLayer);

    private void DisposeDraftLayer()
    {
        draftLayer.Children.Clear();
        RemoveLogicalChild(draftLayer);
    }
}
