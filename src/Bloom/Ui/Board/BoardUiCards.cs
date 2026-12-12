using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Board.OpenUi;
using Bloom.Core;

namespace Bloom.Ui.Board;

/// The live cards of an open board on its canvas: one LiveCardView per live card, hosted in the surface's BoardUiLayer,
/// shown the card's stored program whenever its program, state or pictures change, and taken out when the card is
/// deleted. A write from a view is one SetState through ApplyLocal (one Ctrl+Z step); the content height the layer
/// measures sets the card's height through ApplySystem (never on the undo stack); an agent event goes to
/// BoardUiEvents, and every view follows where its card's action stands (Running for all while the board AI answers on
/// this board). Belongs to the board window, which disposes it before the surface.
internal sealed class BoardUiCards : IDisposable
{
    /// The widest a picture of a live card is decoded at.
    private const int PicturePixels = 1024;

    private readonly BoardUiState state;
    private readonly BoardUiLayer layer;
    private readonly BoardLodCache? images;
    private readonly Dictionary<string, Card> cards = new(StringComparer.Ordinal);

    /// Draft views taken over for cards the board's snapshot does not hold yet, by card id.
    private readonly Dictionary<string, LiveCardView> taken = new(StringComparer.Ordinal);
    private bool disposed;

    /// `images`: the window's decoded pictures (none: every picture shows as an empty frame).
    public BoardUiCards(BoardUiState state, BoardUiLayer layer, BoardLodCache? images, ILiveCardShell? shell = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(layer);
        this.state = state;
        this.layer = layer;
        this.images = images;
        Kit = new LiveCardKit(shell);
        state.SnapshotChanged += Sync;
        layer.ContentHeightChanged += OnContentHeight;
        state.Manager.UiEvents.StateChanged += OnActionState;
        state.Manager.Ai.RunChanged += OnRun;
        Sync();
    }

    /// An agent event went to BoardUiEvents: the card's id and the event sent.
    public event Action<string, OpenUiEvent>? Sent;

    /// What the views draw with; QA swaps its Shell for a recorder.
    public LiveCardKit Kit { get; }

    public IReadOnlyCollection<string> CardIds => cards.Keys;

    public LiveCardView? ViewOf(string itemId) => cards.TryGetValue(itemId, out var card) ? card.View : null;

    /// The board AI's draft of the card `itemId` landed as that card: its view becomes the card's, shown the stored
    /// program in place over the draft's drawing, so what is shown does not blink. A card not in the board's snapshot
    /// yet takes the view when it comes. False when it was not taken (the draft layer disposes the draft then).
    public bool TakeOver(string itemId, LiveCardDraftView draft)
    {
        ArgumentException.ThrowIfNullOrEmpty(itemId);
        ArgumentNullException.ThrowIfNull(draft);
        if (disposed) return false;
        var view = draft.Detach();
        if (state.FindLiveItem(itemId) is not { Kind: BoardItemKind.Ui, Ui: { } ui })
        {
            if (taken.Remove(itemId, out var older)) older.Dispose();
            taken[itemId] = view;
            return true;
        }
        var old = cards.TryGetValue(itemId, out var had) ? had.View : null;
        var card = Host(itemId, view);
        Show(card, ui);
        old?.Dispose();
        SyncActions();
        return true;
    }

    /// Hosts, updates or removes a view for each live card of the board as it stands.
    public void Sync()
    {
        if (disposed) return;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        bool changed = false;
        foreach (var item in state.Doc.Items)
        {
            if (item.Kind != BoardItemKind.Ui || item.DeletedAt is not null || item.Ui is not { } ui) continue;
            seen.Add(item.Id);
            if (!cards.TryGetValue(item.Id, out var card))
            {
                card = Host(item.Id, taken.Remove(item.Id, out var drawn) ? drawn : null);
                changed = true;
            }
            Show(card, ui);
        }
        foreach (string id in cards.Keys.Where(id => !seen.Contains(id)).ToList())
        {
            layer.Remove(id);
            cards[id].View.Dispose();
            cards.Remove(id);
        }
        if (changed) SyncActions();
    }

    /// The theme, the accent or the style changed: every view built again in it.
    public void Restyle()
    {
        foreach (var card in cards.Values) card.View.Restyle();
    }

    /// Writes what is typed in any live card and not written yet (the window is closing).
    public void Flush()
    {
        foreach (var card in cards.Values.ToList()) card.View.Flush();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        state.SnapshotChanged -= Sync;
        layer.ContentHeightChanged -= OnContentHeight;
        state.Manager.UiEvents.StateChanged -= OnActionState;
        state.Manager.Ai.RunChanged -= OnRun;
        foreach (var (id, card) in cards)
        {
            layer.Remove(id);
            card.View.Dispose();
        }
        cards.Clear();
        foreach (var view in taken.Values) view.Dispose();
        taken.Clear();
        Sent = null;
    }

    /// A view's write: the card's whole state replaced, one op on the user's undo stack.
    internal void Write(string itemId, JsonObject written)
    {
        if (disposed || state.FindLiveItem(itemId) is not { Kind: BoardItemKind.Ui }) return;
        try
        {
            state.ApplyOps([BoardUiOps.SetState(state.Session.Ops, itemId, JsonSerializer.SerializeToElement(written))]);
        }
        catch (Exception e) when (e is ObjectDisposedException or KeyNotFoundException or IOException or UnauthorizedAccessException)
        {
            Log.Error("live card write", e);
        }
    }

    /// The layer measured a card's content at `contentHeight`: the card (that plus its header) takes that height, as the
    /// host's bookkeeping (not an undo step of the user's).
    internal void Fit(string itemId, double contentHeight)
    {
        if (disposed || state.FindLiveItem(itemId) is not { Kind: BoardItemKind.Ui } item) return;
        if (BoardUiOps.FitToContent(state.Session.Ops, item, contentHeight + BoardPlacement.CardHeader) is not { } op) return;
        try
        {
            state.Manager.ApplySystem(state.BoardId, [op]);
        }
        catch (Exception e) when (e is ObjectDisposedException or KeyNotFoundException or IOException or UnauthorizedAccessException)
        {
            Log.Error("live card height", e);
        }
    }

    /// A card's view hosted on the layer: `drawn` (a draft's view it takes over) or a new one.
    private Card Host(string itemId, LiveCardView? drawn = null)
    {
        var view = drawn ?? new LiveCardView(Kit);
        view.UsePictures(url => PictureFor(itemId, url));
        view.StateWritten += written => Write(itemId, written);
        view.AgentAction += e => Send(itemId, e);
        view.HandToBoardAi += () => HandOver(itemId);
        view.Changed += () => layer.InvalidatePicture(itemId);
        var card = new Card(view);
        cards[itemId] = card;
        layer.Host(itemId, view, view);
        return card;
    }

    /// Shows a card's stored program, state and pictures in its view, unless none of them changed since it was last
    /// shown; new pictures build the view anew.
    private static void Show(Card card, BoardUi ui)
    {
        string key = KeyOf(ui);
        if (key == card.Key) return;
        bool pictures = card.Pictures != PicturesOf(ui);
        card.Key = key;
        card.Pictures = PicturesOf(ui);
        card.View.Show(BoardUiPrograms.Open(ui), redraw: pictures);
    }

    /// What a view is shown from: when none of it changed, a snapshot of the board (a move, another card) leaves it be.
    private static string KeyOf(BoardUi ui) => string.Join('\n', ui.SurfaceId, ui.Library, ui.Program, Raw(ui.State), PicturesOf(ui));

    private static string PicturesOf(BoardUi ui) => string.Join('\n', ui.Images.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "=" + p.Value));

    private static string Raw(JsonElement value) => value.ValueKind == JsonValueKind.Undefined ? "" : value.GetRawText();

    /// The picture a surface's table (original URL → asset file name) holds for `url`, decoded from the board's assets;
    /// none for a URL it has no asset for (never fetched). The chat's live cards use it too.
    internal static ImageSource? Picture(BoardLodCache? images, string boardDir, IReadOnlyDictionary<string, string>? table, string url)
    {
        if (images is null || table is null || !table.TryGetValue(url, out string? name)) return null;
        if (name is null || !BoardAssets.IsAssetName(name)) return null;
        return images.GetImageNow(boardDir, name[..64], Path.GetExtension(name).TrimStart('.'), PicturePixels);
    }

    private ImageSource? PictureFor(string itemId, string url) => Picture(images, state.BoardDir, state.FindLiveItem(itemId)?.Ui?.Images, url);

    private void Send(string itemId, OpenUiEvent e)
    {
        if (disposed) return;
        state.Manager.UiEvents.Send(state.BoardId, itemId, e);
        Sent?.Invoke(itemId, e);
        SyncActions();
    }

    private void HandOver(string itemId)
    {
        if (disposed) return;
        state.Manager.UiEvents.HandToBoardAi(state.BoardId, itemId);
        SyncActions();
    }

    /// Each view shown where its card's action stands; every one Running while the board AI runs a turn here.
    private void SyncActions()
    {
        if (disposed) return;
        bool answering = state.Manager.Ai.ActiveOn(state.BoardId) is not null;
        foreach (var (id, card) in cards)
        {
            var now = state.Manager.UiEvents.StateOf(state.BoardId, id);
            card.View.SetAgentState(answering && now == BoardUiActionState.None ? BoardUiActionState.Running : now);
        }
    }

    private void OnContentHeight(string itemId, double height)
    {
        if (cards.ContainsKey(itemId)) Fit(itemId, height);
    }

    private void OnActionState(string boardId, string itemId)
    {
        if (boardId == state.BoardId) OnUiThread(SyncActions);
    }

    private void OnRun(BoardAiRunInfo run)
    {
        if (run.BoardId == state.BoardId) OnUiThread(SyncActions);
    }

    private void OnUiThread(Action act)
    {
        if (layer.Dispatcher.CheckAccess()) act();
        else _ = layer.Dispatcher.BeginInvoke(act, DispatcherPriority.Normal);
    }

    /// One hosted card: its view and what it was last shown from.
    private sealed class Card(LiveCardView view)
    {
        public LiveCardView View { get; } = view;

        public string Key { get; set; } = "";

        public string Pictures { get; set; } = "";
    }
}
