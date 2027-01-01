using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Board.Core;
using Bloom.Board.Mcp;
using Bloom.Lab;

namespace Bloom.Board.App;

/// lab_list and board_add_lab_results: the 디자인 실험실 folder read (LabStore) and a session's results placed as the same
/// framed bundle the board's own menus place (LabCards), as one MCP batch. Nothing in the lab is run or deleted.
internal sealed partial class BoardMcpBackend
{
    public Task<IReadOnlyList<BoardMcpLabSession>> ListLabAsync(CancellationToken ct)
    {
        IReadOnlyList<BoardMcpLabSession> list = Finished()
            .Select(s => new BoardMcpLabSession(s.Id, s.Kind.Key(), LabCards.Title(s), new DateTimeOffset(s.Created),
                s.Results.Select(r => Path.GetFileName(r.Path)).Distinct(StringComparer.OrdinalIgnoreCase).ToList()))
            .ToList();
        return Task.FromResult(list);
    }

    /// The files are copied into the board's assets first, then the frame and its cards go in as one batch at the
    /// board's next free place.
    public async Task<IReadOnlyList<string>> AddLabResultsAsync(string boardId, string batchId, string sessionId, CancellationToken ct)
    {
        if (!Listed(boardId)) throw new BoardMcpException("No such board: " + boardId);
        var session = Finished().FirstOrDefault(s => s.Id == sessionId) ?? throw new BoardMcpException("No finished lab session with this id: " + sessionId);
        BoardSession source;
        try
        {
            source = manager.Open(boardId);
        }
        catch (KeyNotFoundException)
        {
            throw new BoardMcpException("No such board: " + boardId);
        }
        var bundle = await Task.Run(() => LabCards.Build(session, source.Dir), ct).ConfigureAwait(false);
        if (bundle.Cards.Count == 0) throw new BoardMcpException("The lab session has no result files left to place.");
        ct.ThrowIfCancellationRequested();
        var ids = new List<string>();
        Apply(boardId, batchId, s =>
        {
            var (frame, cards) = LabCards.Lay(bundle, s.Snapshot());
            ids = [frame.Id, .. cards.Select(c => c.Id)];
            return LabCards.Ops(s.Ops, frame, cards, batchId);
        }, source);
        return ids;
    }

    private static IEnumerable<LabSession> Finished() => LabStore.All().Where(s => s.Results.Count > 0);
}
