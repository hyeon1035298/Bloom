using System;
using System.Windows.Controls;
using Bloom.Board.App;
using Bloom.Board.OpenUi;

namespace Bloom.Ui.Board;

/// A live card the board AI is still writing, for the chat and the board's draft layer: its title and the program as
/// far as it has come, drawn through a LiveCardView in preview (buttons locked, no input) and redrawn as more comes. Only
/// the text that is new goes through its OpenUiStream (a text that is not the last one grown starts a new stream). When
/// the call's answer lands, the owner hands the view over to the real card (Detach) so what is shown does not blink.
internal sealed class LiveCardDraftView : Border, IDisposable
{
    private readonly LiveCardKit kit;
    private OpenUiStream stream = new(BoardUiPrograms.Library);
    private string fed = "";
    private bool disposed;

    public LiveCardDraftView(LiveCardKit kit)
    {
        ArgumentNullException.ThrowIfNull(kit);
        this.kit = kit;
        View = new LiveCardView(kit);
        Child = View;
    }

    /// The view drawing the program so far.
    public LiveCardView View { get; private set; }

    /// The card's header as far as it has come ("" while none).
    public string Title { get; private set; } = "";

    /// The program so far (the whole text, not a piece): what is new since the last call is parsed and drawn.
    public void Feed(string title, string program)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(program);
        if (disposed) return;
        Title = title;
        if (program == fed) return;
        string piece;
        if (program.StartsWith(fed, StringComparison.Ordinal))
        {
            piece = program[fed.Length..];
        }
        else
        {
            stream = new OpenUiStream(BoardUiPrograms.Library);
            piece = program;
        }
        fed = program;
        // a program past a limit comes back refused: nothing is drawn, and the written card says why
        View.Show(OpenUiSession.Open(stream.Push(piece), null, BloomBoardLibrary.Functions), preview: true);
    }

    /// The view leaves this draft for its real card to keep, with no listeners; the draft holds an empty view after.
    public LiveCardView Detach()
    {
        var taken = View;
        Child = null;
        taken.Unhook();
        View = new LiveCardView(kit);
        Child = View;
        return taken;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        View.Dispose();
    }
}
