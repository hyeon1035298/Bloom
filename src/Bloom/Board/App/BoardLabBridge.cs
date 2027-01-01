using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using Bloom.Board.Core;
using Bloom.Core;
using Bloom.Lab;

namespace Bloom.Board.App;

/// 디자인 실험실 and the boards: experiments started from cards, their state on a lab AI task card, and a session's
/// results placed as a framed bundle of cards (LabCards). UI thread.
/// A lab task card (AiTaskSource.Lab, LabSessionId set) follows its session while its board is open: each LabStore change
/// brings the cards of every open board up to date, and when a done session has results the card has not placed yet
/// (PlacedLabResults), they go beside it as a new bundle. A board that is closed is left as it is and catches up at the
/// first lab change after it is open again (Refresh can be called when a board opens to catch up at once).
internal sealed class BoardLabBridge : IDisposable
{
    private const double TaskW = 280, TaskH = 140;

    /// The longest name stem a staged input gets.
    private const int MaxStem = 60;

    /// How long staged inputs are kept for a lab that has not taken them in yet.
    private static readonly TimeSpan StagingKeep = TimeSpan.FromDays(1);

    /// Beside the lab's sessions (never listed as one: LabStore reads only its kinds' folders), so it follows --data and
    /// DataWipe may clear it.
    private static string StagingRoot => Path.Combine(LabStore.Root, "board-inputs");

    private readonly BoardManager manager;
    private readonly BoardManagerOptions options;
    private bool refreshQueued;
    private bool disposed;

    public BoardLabBridge(BoardManager manager, BoardManagerOptions options)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(options);
        this.manager = manager;
        this.options = options;
        LabStore.Changed += OnLabChanged;
    }

    /// Whether experiments can be started from cards (the host plugged the lab in).
    public bool CanStart => options.StartLab is not null;

    /// Whether OpenSession shows anything.
    public bool CanOpen => options.OpenLab is not null;

    /// Whether StopSession reaches a run.
    public bool CanStop => options.StopLab is not null;

    /// Sessions with at least one result, newest first.
    public IReadOnlyList<BoardLabSessionInfo> Finished() =>
        LabStore.All().Where(s => s.Results.Count > 0)
            .Select(s => new BoardLabSessionInfo(s.Id, s.Kind, LabCards.Title(s), s.Created, s.Status, s.Results.Count))
            .ToList();

    /// True when `item` can be an input of `kind`: an image card's picture or a file pin's or a type specimen's file of a
    /// type the kind's start panel takes.
    public bool Takes(LabKind kind, BoardItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return ExtensionOf(item) is { Length: > 0 } ext && LabCards.Takes(kind, "input." + ext);
    }

    /// `kind` started with the cards' files; its lab AI task card placed beside them → that card's id, null when none
    /// of the cards could go.
    public string? StartFromCards(string boardId, LabKind kind, IReadOnlyList<string> itemIds)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        if (options.StartLab is not { } start) return null;
        List<(BoardItem Item, string File)> inputs;
        try
        {
            string dir = manager.BoardDir(boardId);
            var doc = manager.Snapshot(boardId);
            inputs = itemIds.Distinct(StringComparer.Ordinal)
                .Select(id => doc.Items.Find(i => i.Id == id && i.DeletedAt is null))
                .OfType<BoardItem>()
                .Where(i => Takes(kind, i))
                .Select(i => (Item: i, File: FileOf(i, dir)))
                .Where(f => f.File is not null)
                .Select(f => (f.Item, f.File!))
                .ToList();
        }
        catch (Exception e) when (e is KeyNotFoundException or ObjectDisposedException)
        {
            Log.Error("board lab start", e);
            return null;
        }
        if (inputs.Count == 0) return null;
        LabSession? session;
        try
        {
            session = start(kind, Stage(inputs, manager.Snapshot(boardId).Meta.Title));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("board lab start", e);
            return null;
        }
        if (session is null) return null;
        return PlaceTaskCard(boardId, kind, session, inputs.Select(i => i.Item.Id).ToList());
    }

    /// The session's results as a framed bundle with its top-left at (x, y) (null: the next free place), one Ctrl+Z
    /// step → the ids placed, the frame's first; empty when there is nothing to place.
    public IReadOnlyList<string> PlaceSession(string boardId, string sessionId, double? x = null, double? y = null)
    {
        if (Find(sessionId) is not { } session) return [];
        try
        {
            var bundle = LabCards.Build(session, manager.BoardDir(boardId));
            if (bundle.Cards.Count == 0) return [];
            string batch = BoardOpFactory.NewBatchId();
            var ids = new List<string>();
            var ops = manager.Read(boardId, s =>
            {
                var (frame, cards) = LabCards.Lay(bundle, s.Snapshot(), x, y);
                ids = [frame.Id, .. cards.Select(c => c.Id)];
                return LabCards.Ops(s.Ops, frame, cards, batch);
            });
            manager.ApplyLocal(boardId, ops);
            return ids;
        }
        catch (Exception e) when (e is KeyNotFoundException or ObjectDisposedException)
        {
            Log.Error("board lab place", e);
            return [];
        }
    }

    /// The session's screen in the lab.
    public void OpenSession(string sessionId) => options.OpenLab?.Invoke(sessionId);

    /// The session's run stopped; its task card follows when the lab saves the session as stopped.
    public void StopSession(string sessionId) => options.StopLab?.Invoke(sessionId);

    /// Every lab task card on the open boards brought up to date with its session: its status and summary, and the
    /// results of a done session it has not placed yet put beside it as a bundle (one Ctrl+Z step) linked from it.
    public void Refresh()
    {
        if (disposed) return;
        Dictionary<string, LabSession>? sessions = null;
        foreach (string boardId in manager.OpenBoardIds)
        {
            List<BoardItem> cards;
            try
            {
                cards = manager.ReadOpen(boardId, s => s.Snapshot().Items
                    .Where(i => i.DeletedAt is null && i.AiTask is { SourceKind: AiTaskSource.Lab, LabSessionId.Length: > 0 })
                    .ToList());
            }
            catch (Exception e) when (e is KeyNotFoundException or ObjectDisposedException)
            {
                continue; // closed meanwhile
            }
            if (cards.Count == 0) continue;
            if (sessions is null)
            {
                sessions = new Dictionary<string, LabSession>(StringComparer.Ordinal);
                foreach (var s in LabStore.All()) sessions.TryAdd(s.Id, s);
            }
            foreach (var card in cards)
            {
                if (!sessions.TryGetValue(card.AiTask!.LabSessionId!, out var session))
                {
                    if (card.AiTask.Status != AiTaskStatus.Running) continue;
                    session = new LabSession { Id = card.AiTask.LabSessionId!, Status = LabStatus.Stopped }; // deleted in the lab: no run is behind the card
                }
                try
                {
                    Follow(boardId, card, session);
                }
                catch (Exception e) when (e is KeyNotFoundException or ObjectDisposedException or IOException or UnauthorizedAccessException)
                {
                    Log.Error("board lab card", e);
                }
            }
        }
    }

    /// The task card's status for a session's: a session waiting at its start panel (Type QA's questions) shows Question,
    /// a stopped one Failed.
    internal static AiTaskStatus StatusOf(string labStatus) => labStatus switch
    {
        LabStatus.New => AiTaskStatus.Question,
        LabStatus.Running => AiTaskStatus.Running,
        LabStatus.Done => AiTaskStatus.Done,
        _ => AiTaskStatus.Failed,
    };

    /// The file a card holds: an image card's asset, a file pin's asset or linked file, a type specimen's font file;
    /// null when there is none or it is gone.
    internal static string? FileOf(BoardItem item, string boardDir)
    {
        string? path = item.Kind switch
        {
            BoardItemKind.Image when item.Image is { } image && BoardAssets.IsSha256(image.AssetHash) => BoardAssets.AssetPath(boardDir, image.AssetHash, image.Extension),
            BoardItemKind.FilePin when item.FilePin is { StorageMode: FilePinStorageMode.Embedded } pin && BoardAssets.IsSha256(pin.Sha256) => BoardAssets.AssetPath(boardDir, pin.Sha256!, pin.Extension),
            BoardItemKind.FilePin when item.FilePin is { StorageMode: FilePinStorageMode.LocalPath, LocalPath.Length: > 0 } pin => pin.LocalPath,
            BoardItemKind.Typo when item.Typo is { } typo && BoardAssets.IsSha256(typo.AssetHash) => BoardAssets.AssetPath(boardDir, typo.AssetHash!, typo.AssetExtension ?? ""),
            _ => null,
        };
        return path is not null && File.Exists(path) ? path : null;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        LabStore.Changed -= OnLabChanged;
    }

    private static string? ExtensionOf(BoardItem item) => item.Kind switch
    {
        BoardItemKind.Image => item.Image?.Extension,
        BoardItemKind.FilePin => item.FilePin?.Extension,
        BoardItemKind.Typo => item.Typo?.AssetHash is not null ? item.Typo.AssetExtension : null,
        _ => null,
    };

    private static LabSession? Find(string sessionId) => LabStore.All().FirstOrDefault(s => s.Id == sessionId);

    /// The cards' files copied under names a person reads (a file pin's own name, the font's family, else the board's
    /// title): the board keeps them under content hashes, and the lab names a session after its first input. The copies
    /// stay until the lab has taken them in (Type QA copies its inputs only when its run starts); folders older than
    /// StagingKeep go at the next start.
    private static List<string> Stage(IEnumerable<(BoardItem Item, string File)> inputs, string boardTitle)
    {
        ClearOldStaging();
        string dir = Path.Combine(StagingRoot, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var staged = new List<string>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (item, file) in inputs)
        {
            string stem = SafeStem(item switch
            {
                { FilePin: { } pin } => Path.GetFileNameWithoutExtension(pin.FileName),
                { Typo.FontFamily: { Length: > 0 } family } => family,
                _ => boardTitle,
            });
            string ext = Path.GetExtension(file);
            string name = stem + ext;
            for (int n = 2; !used.Add(name); n++) name = $"{stem} {n}{ext}";
            string target = Path.Combine(dir, name);
            File.Copy(file, target);
            staged.Add(target);
        }
        return staged;
    }

    private static void ClearOldStaging()
    {
        if (!Directory.Exists(StagingRoot)) return;
        foreach (string dir in Directory.GetDirectories(StagingRoot))
        {
            try
            {
                if (DateTime.UtcNow - Directory.GetCreationTimeUtc(dir) > StagingKeep) DataWipe.Delete(dir);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log.Error("board lab staging", e);
            }
        }
    }

    /// A file name stem without the characters Windows refuses, at most MaxStem long; "board" when nothing is left.
    private static string SafeStem(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        string clean = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim().TrimEnd('.');
        if (clean.Length > MaxStem) clean = clean[..MaxStem].TrimEnd();
        return clean.Length > 0 ? clean : "board";
    }

    /// A burst of lab saves (a run saves at every stage) is one Refresh once the UI is idle; without a dispatcher (tests,
    /// headless runs) it runs at once.
    private void OnLabChanged()
    {
        if (disposed) return;
        var ui = Application.Current?.Dispatcher;
        if (ui is null || ui.HasShutdownStarted)
        {
            Refresh();
            return;
        }
        if (refreshQueued) return;
        refreshQueued = true;
        ui.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            refreshQueued = false;
            Refresh();
        }));
    }

    /// The lab task card beside the first input, a dashed link from each input to it, one Ctrl+Z step → its id.
    private string? PlaceTaskCard(string boardId, LabKind kind, LabSession session, List<string> sources)
    {
        var card = BoardItem.Create(BoardItemKind.AiTask);
        card.AiTask!.SourceKind = AiTaskSource.Lab;
        card.AiTask.LabKind = kind.Key();
        card.AiTask.LabSessionId = session.Id;
        card.AiTask.Status = StatusOf(session.Status);
        card.AiTask.Summary = Tr("실험실에서 시작했습니다.", "Started in the lab.");
        card.AiTask.SourceItemIds = sources;
        (card.W, card.H) = (TaskW, TaskH);
        string batch = BoardOpFactory.NewBatchId();
        try
        {
            var ops = manager.Read(boardId, s =>
            {
                var doc = s.Snapshot();
                var place = new BoardPlacement(doc);
                var first = doc.Items.Find(i => i.Id == sources[0]);
                (card.X, card.Y) = first is not null ? LabCards.FreeSpot(doc, BoardPlacement.Beside(first), card.W, card.H) : place.Next(card.W, card.H, null);
                card.Z = place.NextZ();
                long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                var made = new List<BoardOp> { s.Ops.UpsertItem(card, batch) };
                foreach (string source in sources)
                    made.Add(s.Ops.UpsertLink(new BoardLink { Id = BoardOpFactory.NewId(), FromId = source, ToId = card.Id, Style = LinkStyle.DashedAiSource, CreatedAt = now }, batch));
                return made;
            });
            manager.ApplyLocal(boardId, ops);
            return card.Id;
        }
        catch (Exception e) when (e is KeyNotFoundException or ObjectDisposedException)
        {
            Log.Error("board lab card", e);
            return null;
        }
    }

    /// One lab task card brought up to date: new results of a done session placed beside it (the user's Ctrl+Z step),
    /// then its status, summary and lists as the host's own bookkeeping (never on the Ctrl+Z stack).
    private void Follow(string boardId, BoardItem card, LabSession session)
    {
        var task = card.AiTask!;
        var status = StatusOf(session.Status);
        string summary = session.Status switch
        {
            LabStatus.Stopped => Tr("작업이 멈췄습니다.", "The job stopped."),
            LabStatus.Failed when session.Error is { Length: > 0 } error => BoardAiCoordinator.Clip(error, BoardAiCoordinator.MaxCardSummary),
            _ => task.Summary,
        };
        var results = task.ResultItemIds.ToList();
        var placed = task.PlacedLabResults.ToList();
        if (session.Status == LabStatus.Done && LabCards.Keys(session).Any(k => !placed.Contains(k, StringComparer.OrdinalIgnoreCase)))
        {
            var bundle = LabCards.Build(session, manager.BoardDir(boardId), placed);
            placed.AddRange(bundle.Keys);
            if (bundle.Cards.Count > 0)
            {
                results.AddRange(PlaceBeside(boardId, card, bundle));
                summary = Tr($"결과 카드 {bundle.Cards.Count}개를 놓았습니다.", $"Placed {bundle.Cards.Count} result cards.");
            }
        }
        string id = card.Id;
        var ops = manager.ReadOpen<List<BoardOp>>(boardId, s =>
        {
            if (s.Reducer.FindItem(id) is not { DeletedAt: null, AiTask: { } now }) return [];
            var set = new List<BoardOp>();
            if (now.Status != status) set.Add(s.Ops.SetField(id, "aiTask.status", status));
            if (now.Summary != summary) set.Add(s.Ops.SetField(id, "aiTask.summary", summary));
            if (!now.ResultItemIds.SequenceEqual(results, StringComparer.Ordinal)) set.Add(s.Ops.SetField(id, "aiTask.resultItemIds", results));
            if (!now.PlacedLabResults.SequenceEqual(placed, StringComparer.Ordinal)) set.Add(s.Ops.SetField(id, "aiTask.placedLabResults", placed));
            return set;
        });
        if (ops.Count > 0) manager.ApplySystem(boardId, ops);
    }

    /// The bundle beside the task card with a dashed link from the card to its frame, one Ctrl+Z step → the ids placed.
    private List<string> PlaceBeside(string boardId, BoardItem card, LabBundle bundle)
    {
        string batch = BoardOpFactory.NewBatchId();
        var ids = new List<string>();
        var ops = manager.ReadOpen(boardId, s =>
        {
            var (frame, cards) = LabCards.Lay(bundle, s.Snapshot(), beside: card);
            ids = [frame.Id, .. cards.Select(c => c.Id)];
            var link = new BoardLink { Id = BoardOpFactory.NewId(), FromId = card.Id, ToId = frame.Id, Style = LinkStyle.DashedAiSource, CreatedAt = frame.CreatedAt };
            return (IReadOnlyList<BoardOp>)[.. LabCards.Ops(s.Ops, frame, cards, batch), s.Ops.UpsertLink(link, batch)];
        });
        manager.ApplyLocal(boardId, ops);
        return ids;
    }
}
