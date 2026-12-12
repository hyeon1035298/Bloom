using System;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Bloom.Board.Core;
using Bloom.Board.OpenUi;

namespace Bloom.Board.Host;

/// Host-side validator for decrypted peer envelopes: verifies sender-bound AAD, role-scoped OpKinds, anti-spoof
/// author/actor ids, future clock bounds, host-only field stripping, prototype keys, coordinates, live cards (a guest
/// writes only their state), lease TTL clamping and chat clean-up. What it hands back is rebuilt from the fields it knows (anything else the guest added is gone), and
/// that, sealed again, is all the others ever get of the guest's envelope.
internal static class BoardHostFrameValidator
{
    public const long MaxLeaseDurationMs = 60_000;

    /// How far a guest's chat time may sit from the host's clock.
    public const long MaxChatSkewMs = 300_000;

    /// The largest |x|, |y|, |w| or |h| a guest may give a card, frame, stamp, comment or pointer.
    public const double MaxCoordinate = 1_000_000;

    private const int MaxIdLength = 128;
    private const int MaxDepth = 32;

    private sealed record InboundLease(string? ItemId, EditingLease? Lease);

    public static bool TryValidateInbound(
        byte[] key,
        string boardId,
        string clientId,
        string peerNick,
        ShareRole role,
        string channel,
        byte[] envelope,
        long nowMs,
        out byte[] sanitizedPlaintext)
    {
        sanitizedPlaintext = [];
        if (string.IsNullOrEmpty(boardId) || string.IsNullOrEmpty(clientId)) return false;
        if (!BoardCrypto.TryOpen(key, envelope, BoardHostProtocol.Aad(boardId, channel, clientId), out byte[]? plain)) return false;

        try
        {
            return channel switch
            {
                BoardHostProtocol.Op when role == ShareRole.Edit => ValidateOp(plain, clientId, peerNick, nowMs, reviewOnly: false, out sanitizedPlaintext),
                BoardHostProtocol.Review => ValidateOp(plain, clientId, peerNick, nowMs, reviewOnly: true, out sanitizedPlaintext),
                BoardHostProtocol.Lease when role == ShareRole.Edit => ValidateLease(plain, clientId, peerNick, nowMs, out sanitizedPlaintext),
                BoardHostProtocol.Chat => ValidateChat(plain, clientId, peerNick, role, nowMs, out sanitizedPlaintext),
                BoardHostProtocol.Cursor => ValidateCursor(plain, out sanitizedPlaintext),
                _ => false,
            };
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or ArgumentException)
        {
            return false;
        }
    }

    /// A pointer's {x, y}: finite numbers within ±MaxCoordinate, and "laser", the press number while its laser is down:
    /// a whole number from 0, or absent. Written back as exactly that object.
    public static bool TryReadCursor(ReadOnlySpan<byte> plain, out BoardPointer pointer)
    {
        pointer = default;
        using var doc = JsonDocument.Parse(plain.ToArray());
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("x", out var xe) || !IsCoordinate(xe, out double x)
            || !root.TryGetProperty("y", out var ye) || !IsCoordinate(ye, out double y)) return false;
        int? laser = null;
        if (root.TryGetProperty("laser", out var le) && le.ValueKind != JsonValueKind.Null)
        {
            if (le.ValueKind != JsonValueKind.Number || !le.TryGetInt32(out int press) || press < 0) return false;
            laser = press;
        }
        pointer = new BoardPointer(x, y, laser);
        return true;
    }

    public static byte[] CursorJson(BoardPointer p) => p.Laser is { } laser
        ? JsonSerializer.SerializeToUtf8Bytes(new { x = p.X, y = p.Y, laser }, BoardJson.Line)
        : JsonSerializer.SerializeToUtf8Bytes(new { x = p.X, y = p.Y }, BoardJson.Line);

    private static bool ValidateCursor(byte[] plain, out byte[] sanitized)
    {
        sanitized = [];
        if (!TryReadCursor(plain, out var pointer)) return false;
        sanitized = CursorJson(pointer);
        return true;
    }

    private static bool ValidateOp(byte[] plain, string clientId, string peerNick, long nowMs, bool reviewOnly, out byte[] sanitized)
    {
        sanitized = [];
        var op = JsonSerializer.Deserialize<BoardOp>(plain, BoardJson.Line);
        if (op is not { IsWellFormed: true } || !string.Equals(op.ActorId, clientId, StringComparison.Ordinal)) return false;
        // the review channel adds marks and takes marks away; whose marks a view link may take, the bridge checks
        if (reviewOnly && op.Kind is not (OpKind.UpsertComment or OpKind.UpsertStamp or OpKind.UpsertStroke or OpKind.DeleteStamp or OpKind.DeleteStroke)) return false;
        if (!Hlc.IsWithinFutureDrift(op.Hlc, nowMs)) return false;
        if (op.OpId.Length > MaxIdLength || op.TargetId.Length > MaxIdLength || op.BatchId is { Length: > MaxIdLength }) return false;
        if (BoardAssets.StripInboundOp(op) is not { } clean) return false;
        if (clean.Kind == OpKind.SetField)
        {
            if (clean.Field is not { } field || !BoardReducer.IsField(field)) return false;
            if (field.Equals("author", StringComparison.OrdinalIgnoreCase)) return false; // a comment's author is the host's to set
            if (IsHostWrittenImageField(field)) return false;
            if (!CheckLiveCardField(field, clean.Value)) return false;
            if (clean.Value is { } value && !CheckField(field, value)) return false;
        }
        else if (OpKinds.IsUpsert(clean.Kind))
        {
            if (clean.Value is not { ValueKind: JsonValueKind.Object } value || JsonNode.Parse(value.GetRawText()) is not JsonObject entity) return false;
            if (HasPrototypeKey(entity, 0)) return false;
            if (clean.Kind == OpKind.UpsertItem && CarriesLiveCard(value)) return false;
            if (!CheckPlace(clean.Kind, entity)) return false;
            if (clean.Kind == OpKind.UpsertComment) entity["author"] = peerNick;
            if (clean.Kind == OpKind.UpsertItem && TryGetPropertyIgnoreCase(entity, "image", out var image) && image is JsonObject picture)
                foreach (string name in HostWrittenImageFields) RemoveIgnoreCase(picture, name);
            clean = clean with { Value = BoardJson.Parse(entity.ToJsonString()) };
        }
        // rebuilt from BoardOp's own fields: anything else the guest put in the op is not passed on
        clean = new BoardOp(clean.OpId, clean.Hlc, clientId, clean.BatchId, clean.TargetId, clean.Kind, clean.Field, clean.Value);
        sanitized = JsonSerializer.SerializeToUtf8Bytes(clean, BoardJson.Line);
        return true;
    }

    /// A SetField's value for a place field: x and y finite within ±MaxCoordinate, w and h above 0 as well.
    private static bool CheckField(string field, JsonElement value)
    {
        if (value.ValueKind is JsonValueKind.Object or JsonValueKind.Array && HasPrototypeKey(JsonNode.Parse(value.GetRawText()), 0)) return false;
        return field switch
        {
            "x" or "y" => IsCoordinate(value, out _),
            "w" or "h" => IsCoordinate(value, out double size) && size > 0,
            _ => true,
        };
    }

    /// A live card's program is the host's agents' to write: a guest writes none of its payload but the state, never
    /// turns a card into one, and its state stays within OpenUiLimits with no prototype key anywhere. Only an edit link
    /// gets here with a SetField at all (a view link's channel takes comments, stamps and strokes, and deletes of the last two).
    private static bool CheckLiveCardField(string field, JsonElement? value)
    {
        if (field.Equals("kind", StringComparison.OrdinalIgnoreCase)) return value is not { } kind || !ReadsAsLiveCard(kind);
        if (!BoardUiOps.IsPayloadField(field)) return true;
        return string.Equals(field, BoardUiOps.StateField, StringComparison.Ordinal) && value is { ValueKind: JsonValueKind.Object } state && IsStateWithinLimits(state);
    }

    /// An upserted card that is a live card or carries a live card's payload under any other kind (an empty "ui": every
    /// card's upsert names each payload, null for the kinds it is not).
    private static bool CarriesLiveCard(JsonElement entity)
    {
        foreach (var p in entity.EnumerateObject())
        {
            if (BoardUiOps.IsPayloadField(p.Name) && p.Value.ValueKind != JsonValueKind.Null) return true;
            if (p.Name.Equals("kind", StringComparison.OrdinalIgnoreCase) && ReadsAsLiveCard(p.Value)) return true;
        }
        return false;
    }

    /// Whether the reducer would read `kind` as BoardItemKind.Ui (by name in any case, or by number).
    private static bool ReadsAsLiveCard(JsonElement kind)
    {
        try
        {
            return kind.Deserialize<BoardItemKind>(BoardJson.Line) == BoardItemKind.Ui;
        }
        catch (JsonException)
        {
            return false; // not a kind this build reads: the card stays hidden
        }
    }

    /// At most OpenUiLimits.MaxStateBytes as stored, MaxStateDepth deep, no string past MaxStringLength, no prototype key.
    private static bool IsStateWithinLimits(JsonElement state) =>
        JsonSerializer.SerializeToUtf8Bytes(state, BoardJson.Line).Length <= OpenUiLimits.MaxStateBytes && IsPlainData(state, 1);

    private static bool IsPlainData(JsonElement value, int depth)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                if (depth > OpenUiLimits.MaxStateDepth) return false;
                foreach (var p in value.EnumerateObject())
                    if (BoardReducer.IsPrototypeKey(p.Name) || p.Name.Length > OpenUiLimits.MaxStringLength || !IsPlainData(p.Value, depth + 1)) return false;
                return true;
            case JsonValueKind.Array:
                if (depth > OpenUiLimits.MaxStateDepth) return false;
                foreach (var child in value.EnumerateArray())
                    if (!IsPlainData(child, depth + 1)) return false;
                return true;
            case JsonValueKind.String:
                return value.GetString()!.Length <= OpenUiLimits.MaxStringLength;
            default:
                return true;
        }
    }

    /// An image card's fields the host writes (who put it there, its colour strip): a guest's are dropped from its upload
    /// and a guest's SetField of them, or of the whole image, is refused.
    private static readonly string[] HostWrittenImageFields = ["addedBy", "paletteHex"];

    private static bool IsHostWrittenImageField(string field)
    {
        if (field.Equals("image", StringComparison.OrdinalIgnoreCase)) return true;
        foreach (string name in HostWrittenImageFields)
            if (field.Equals("image." + name, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static bool TryGetPropertyIgnoreCase(JsonObject node, string name, out JsonNode? value)
    {
        foreach (var (key, child) in node)
            if (key.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                value = child;
                return true;
            }
        value = null;
        return false;
    }

    private static void RemoveIgnoreCase(JsonObject node, string name)
    {
        foreach (string key in node.Select(p => p.Key).Where(k => k.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList()) node.Remove(key);
    }

    /// Cards, frames and stamps need a finite place and a size above 0; a comment a finite place.
    private static bool CheckPlace(OpKind kind, JsonObject entity)
    {
        bool sized = kind is OpKind.UpsertItem or OpKind.UpsertFrame or OpKind.UpsertStamp;
        if (!sized && kind != OpKind.UpsertComment) return true;
        if (!Coordinate(entity, "x", required: false, out _) || !Coordinate(entity, "y", required: false, out _)) return false;
        if (!sized) return true;
        return Coordinate(entity, "w", required: true, out double w) && w > 0
            && Coordinate(entity, "h", required: true, out double h) && h > 0;
    }

    private static bool Coordinate(JsonObject entity, string name, bool required, out double value)
    {
        value = 0;
        if (!entity.TryGetPropertyValue(name, out var node) || node is null) return !required;
        return node is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue(out value) && Within(value);
    }

    private static bool IsCoordinate(JsonElement element, out double value)
    {
        value = 0;
        return element.ValueKind == JsonValueKind.Number && element.TryGetDouble(out value) && Within(value);
    }

    private static bool Within(double value) => double.IsFinite(value) && Math.Abs(value) <= MaxCoordinate;

    /// A "__proto__", "prototype" or "constructor" key anywhere in it (a viewer's JavaScript must never meet one).
    private static bool HasPrototypeKey(JsonNode? node, int depth)
    {
        if (depth > MaxDepth) return true;
        switch (node)
        {
            case JsonObject obj:
                foreach (var (name, child) in obj)
                    if (BoardReducer.IsPrototypeKey(name) || HasPrototypeKey(child, depth + 1)) return true;
                return false;
            case JsonArray array:
                foreach (var child in array)
                    if (HasPrototypeKey(child, depth + 1)) return true;
                return false;
            default:
                return false;
        }
    }

    /// `{ itemId, lease }` only: the lease's actor and nickname are the guest's own, its end at most MaxLeaseDurationMs on.
    private static bool ValidateLease(byte[] plain, string clientId, string peerNick, long nowMs, out byte[] sanitized)
    {
        sanitized = [];
        var payload = JsonSerializer.Deserialize<InboundLease>(plain, BoardJson.Line);
        if (payload is not { Lease: { } nested } || string.IsNullOrWhiteSpace(payload.ItemId) || payload.ItemId.Length > MaxIdLength) return false;
        if (!string.Equals(nested.ActorId, clientId, StringComparison.Ordinal)) return false;
        var clamped = new EditingLease
        {
            ActorId = clientId,
            Nickname = peerNick,
            LeaseUntilUtcMs = Math.Min(nested.LeaseUntilUtcMs, nowMs + MaxLeaseDurationMs),
        };
        sanitized = JsonSerializer.SerializeToUtf8Bytes(new { itemId = payload.ItemId, lease = clamped }, BoardJson.Line);
        return true;
    }

    /// One BoardChatMessage: the guest's id, nickname and role, its time near the host's clock, text without control or
    /// direction characters and within BoardChatLog.MaxTextLength.
    private static bool ValidateChat(byte[] plain, string clientId, string peerNick, ShareRole role, long nowMs, out byte[] sanitized)
    {
        sanitized = [];
        var msg = JsonSerializer.Deserialize<BoardChatMessage>(plain, BoardJson.Line);
        if (msg is null || string.IsNullOrWhiteSpace(msg.Id)) return false;
        if (!string.Equals(msg.AuthorId, clientId, StringComparison.Ordinal)) return false;
        string roleName = BoardHostProtocol.RoleName(role);
        if (!string.IsNullOrEmpty(msg.Role) && !string.Equals(msg.Role, roleName, StringComparison.Ordinal)) return false;
        var clean = BoardChatLog.Clean(msg with
        {
            AuthorId = clientId,
            AuthorNick = peerNick,
            Role = roleName,
            Text = CleanText(msg.Text),
            CreatedAt = Math.Clamp(msg.CreatedAt, nowMs - MaxChatSkewMs, nowMs + MaxChatSkewMs),
        });
        if (clean.Id.Length == 0 || clean.Text.Length == 0) return false;
        // the record's own fields only: a spoofed "mine" or any other extra property is not passed on
        sanitized = JsonSerializer.SerializeToUtf8Bytes(clean, BoardJson.Line);
        return true;
    }

    /// Chat text without control characters (line breaks kept) and direction overrides.
    internal static string CleanText(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var sb = new StringBuilder(Math.Min(text.Length, BoardChatLog.MaxTextLength + 1));
        foreach (char c in text)
        {
            if (sb.Length > BoardChatLog.MaxTextLength) break; // Clean clamps the rest
            if ((char.IsControl(c) && c != '\n') || IsBidiControl(c)) continue;
            sb.Append(c);
        }
        return sb.ToString();
    }

    /// U+202A–U+202E, U+2066–U+2069, U+200E, U+200F and U+061C.
    private static bool IsBidiControl(char c) =>
        c is (>= (char)0x202A and <= (char)0x202E) or (>= (char)0x2066 and <= (char)0x2069) or (char)0x200E or (char)0x200F or (char)0x061C;
}
