using System;
using System.Collections.Generic;
using System.Text.Json;

namespace Bloom.Board.Core;

/// The ops that make and change a live card. Which write path takes them decides undo: the card and its components
/// come from an agent's batch (BoardManager.ApplyAiBatch), the user's input to ui.data goes through ApplyLocal (one
/// Ctrl+Z per write), and the height the host measured through ApplySystem (never on the undo stack; the width stays
/// the user's).
internal static class BoardUiOps
{
    /// The payload's own field; a guest writes none of it but DataField.
    public const string PayloadField = "ui";

    public const string ComponentsField = "ui.components";

    public const string DataField = "ui.data";

    public const string TitleField = "ui.title";

    public const string ImagesField = "ui.images";

    /// The header alone plus a line of content: a live card is never measured shorter.
    public const double MinHeight = 48;

    /// The tallest a measured card gets (the web viewer clamps a card's size to the same).
    public const double MaxHeight = 8000;

    /// A new live card of `ui` at (x, y), `w` wide and `h` tall until the host measures it.
    public static BoardItem NewCard(BoardUi ui, double x, double y, double w, double h, long? nowUtcMs = null)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentException.ThrowIfNullOrEmpty(ui.SurfaceId);
        RequireKind(ui.Components, JsonValueKind.Array, nameof(ui));
        RequireKind(ui.Data, JsonValueKind.Object, nameof(ui));
        var card = BoardItem.Create(BoardItemKind.Ui, nowUtcMs);
        card.Ui = ui;
        (card.X, card.Y, card.W, card.H) = (x, y, w, FitHeight(h));
        return card;
    }

    /// The card placed, as one op of the agent's batch.
    public static BoardOp Create(BoardOpFactory ops, BoardItem card, string batchId)
    {
        ArgumentNullException.ThrowIfNull(ops);
        ArgumentNullException.ThrowIfNull(card);
        if (card.Kind != BoardItemKind.Ui || card.Ui is null) throw new ArgumentException("not a live card", nameof(card));
        return ops.UpsertItem(card, batchId);
    }

    /// The whole data model replaced (a JSON object). The user's input passes no batch: each write is its own Ctrl+Z.
    public static BoardOp SetData(BoardOpFactory ops, string itemId, JsonElement data, string? batchId = null)
    {
        ArgumentNullException.ThrowIfNull(ops);
        RequireKind(data, JsonValueKind.Object, nameof(data));
        return ops.SetField(itemId, DataField, data, batchId);
    }

    /// The whole component list replaced (a JSON array); the agent's.
    public static BoardOp SetComponents(BoardOpFactory ops, string itemId, JsonElement components, string batchId)
    {
        ArgumentNullException.ThrowIfNull(ops);
        RequireKind(components, JsonValueKind.Array, nameof(components));
        return ops.SetField(itemId, ComponentsField, components, batchId);
    }

    /// The header's title; the agent's.
    public static BoardOp SetTitle(BoardOpFactory ops, string itemId, string title, string batchId)
    {
        ArgumentNullException.ThrowIfNull(ops);
        ArgumentNullException.ThrowIfNull(title);
        return ops.SetField(itemId, TitleField, title, batchId);
    }

    /// The pictures the surface may show (original URL → asset file name), the whole table at once; the agent's.
    public static BoardOp SetImages(BoardOpFactory ops, string itemId, IReadOnlyDictionary<string, string> images, string batchId)
    {
        ArgumentNullException.ThrowIfNull(ops);
        ArgumentNullException.ThrowIfNull(images);
        return ops.SetField(itemId, ImagesField, new Dictionary<string, string>(images, StringComparer.Ordinal), batchId);
    }

    /// The card's height set to what the host measured its content at; null when it is that tall already. Applied with
    /// BoardManager.ApplySystem, so it never lands on the undo stack.
    public static BoardOp? FitToContent(BoardOpFactory ops, BoardItem card, double measuredHeight)
    {
        ArgumentNullException.ThrowIfNull(ops);
        ArgumentNullException.ThrowIfNull(card);
        double h = FitHeight(measuredHeight);
        return card.H.Equals(h) ? null : ops.SetField(card.Id, "h", h);
    }

    /// A measured height as the card keeps it: whole units (a fraction of a unit of jitter writes nothing), within
    /// MinHeight and MaxHeight.
    public static double FitHeight(double measured) =>
        double.IsFinite(measured) ? Math.Clamp(Math.Ceiling(measured), MinHeight, MaxHeight) : MinHeight;

    /// Whether `field` is part of a live card's payload ("ui" or "ui.*", in any case).
    public static bool IsPayloadField(string field) =>
        field.Equals(PayloadField, StringComparison.OrdinalIgnoreCase)
        || (field.Length > PayloadField.Length && field[PayloadField.Length] == '.' && field.StartsWith(PayloadField, StringComparison.OrdinalIgnoreCase));

    private static void RequireKind(JsonElement value, JsonValueKind kind, string name)
    {
        if (value.ValueKind != kind) throw new ArgumentException($"expected a JSON {kind}, got {value.ValueKind}", name);
    }
}
