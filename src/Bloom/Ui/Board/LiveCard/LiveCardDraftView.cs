using System;
using System.Windows.Controls;

namespace Bloom.Ui.Board;

/// A live card the board AI is still writing, for the chat and the board's draft layer: its title and the program as
/// far as it has come, drawn through a LiveCardView in preview (no input) and redrawn as more comes. When the call's
/// answer lands, the owner hands the view over to the real card (Detach) so what is shown does not blink.
internal sealed class LiveCardDraftView : Border, IDisposable
{
    public LiveCardDraftView(LiveCardKit kit)
    {
        ArgumentNullException.ThrowIfNull(kit);
        View = new LiveCardView(kit);
        Child = View;
    }

    /// The view drawing the program so far.
    public LiveCardView View { get; private set; }

    /// The card's header as far as it has come ("" while none).
    public string Title { get; private set; } = "";

    /// The program so far (the whole text, not a piece): parsed and drawn again when it grew past the last statement.
    public void Feed(string title, string program) => throw new NotImplementedException();

    /// The view leaves this draft for its real card to keep (the draft is empty afterwards).
    public LiveCardView Detach() => throw new NotImplementedException();

    public void Dispose() => View.Dispose();
}
