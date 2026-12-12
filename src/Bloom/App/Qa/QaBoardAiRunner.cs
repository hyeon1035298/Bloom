using System;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Board.App;

namespace Bloom.App;

/// The board AI's runner while Bloom takes QA pictures (`--capture`): no turn ever starts a CLI. A scene that shows a
/// turn sets Script, which plays the events a real runner would raise (text and argument pieces, tool calls) and makes
/// the tool calls itself; without one a turn ends at once as failed.
internal sealed class QaBoardAiRunner : IBoardAiRunner
{
    /// The answer of a turn no scene scripted.
    public const string NoScript = "QA runs no board AI turn";

    /// The one runner of a QA run (the board manager takes it when it is made).
    public static QaBoardAiRunner Shared { get; } = new();

    /// Plays the next turn; null: a turn fails at once.
    public Func<BoardAiLaunch, Action<BoardAiEvent>, CancellationToken, Task<BoardAiRunResult>>? Script { get; set; }

    public Task<BoardAiRunResult> RunAsync(BoardAiLaunch launch, Action<BoardAiEvent> onEvent, CancellationToken ct) =>
        Script is { } script ? script(launch, onEvent, ct) : Task.FromResult(new BoardAiRunResult(false, NoScript));
}
