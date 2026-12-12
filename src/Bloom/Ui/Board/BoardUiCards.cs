using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Board.A2ui;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Core;

namespace Bloom.Ui.Board;

/// The live cards of an open board on its canvas: one A2uiView per live card, hosted in the surface's BoardUiLayer,
/// shown the card's stored surface whenever its components, data or pictures change, and taken out when the card is
/// deleted. A write from a view is one SetData through ApplyLocal (one Ctrl+Z step); the content height the layer
/// measures sets the card's height through ApplySystem (never on the undo stack); an agent action goes to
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
    private bool disposed;

    /// `images`: the window's decoded pictures (none: every picture shows as an empty frame).
    public BoardUiCards(BoardUiState state, BoardUiLayer layer, BoardLodCache? images, IA2uiShell? shell = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(layer);
        this.state = state;
        this.layer = layer;
        this.images = images;
        Kit = new A2uiKit(shell);
        state.SnapshotChanged += Sync;
        layer.ContentHeightChanged += OnContentHeight;
        state.Manager.UiEvents.StateChanged += OnActionState;
        state.Manager.Ai.RunChanged += OnRun;
        Sync();
    }

    /// An agent action went to BoardUiEvents: the card's id and the message sent.
    public event Action<string, JsonObject>? Sent;

    /// What the views draw with; QA swaps its Shell for a recorder.
    public A2uiKit Kit { get; }

    public IReadOnlyCollection<string> CardIds => cards.Keys;

    public A2uiView? ViewOf(string itemId) => cards.TryGetValue(itemId, out var card) ? card.View : null;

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
                card = Host(item.Id);
                changed = true;
            }
            string key = KeyOf(ui);
            if (key == card.Key) continue;
            bool pictures = card.Pictures != PicturesOf(ui);
            card.Key = key;
            card.Pictures = PicturesOf(ui);
            card.View.Show(Load(ui), redraw: pictures);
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
        Sent = null;
    }

    /// A view's write: the card's whole data model replaced, one op on the user's undo stack.
    internal void Write(string itemId, JsonObject data)
    {
        if (disposed || state.FindLiveItem(itemId) is not { Kind: BoardItemKind.Ui }) return;
        try
        {
            state.ApplyOps([BoardUiOps.SetData(state.Session.Ops, itemId, JsonSerializer.SerializeToElement(data))]);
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

    private Card Host(string itemId)
    {
        var view = new A2uiView(Kit, url => PictureFor(itemId, url));
        view.DataWritten += data => Write(itemId, data);
        view.AgentAction += action => Send(itemId, action);
        view.HandToBoardAi += () => HandOver(itemId);
        view.Changed += () => layer.InvalidatePicture(itemId);
        var card = new Card(view);
        cards[itemId] = card;
        layer.Host(itemId, view, view);
        return card;
    }

    private A2uiSurfaceState Load(BoardUi ui) => A2uiSurfaceState.Load(
        ui.SurfaceId,
        ui.CatalogId.Length > 0 ? ui.CatalogId : null,
        ui.SendDataModel,
        NodeOf(ui.Components),
        NodeOf(ui.Data),
        Kit.Catalogs);

    private static JsonNode? NodeOf(JsonElement value) => value.ValueKind == JsonValueKind.Undefined ? null : JsonNode.Parse(value.GetRawText());

    /// What a view is shown from: when none of it changed, a snapshot of the board (a move, another card) leaves it be.
    private static string KeyOf(BoardUi ui) => string.Join('\n',
        ui.SurfaceId, ui.CatalogId, ui.SendDataModel ? "1" : "0", Raw(ui.Components), Raw(ui.Data), PicturesOf(ui));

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

    private void Send(string itemId, A2uiNodeAction action)
    {
        if (disposed) return;
        var message = action.ToMessage(DateTimeOffset.UtcNow);
        state.Manager.UiEvents.Send(state.BoardId, itemId, message);
        Sent?.Invoke(itemId, message);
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
    private sealed class Card(A2uiView view)
    {
        public A2uiView View { get; } = view;

        public string Key { get; set; } = "";

        public string Pictures { get; set; } = "";
    }
}
