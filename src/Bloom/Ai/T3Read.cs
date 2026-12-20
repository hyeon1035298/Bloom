using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Bloom.Ai;

/// Stock T3 bounds an entire MCP response by bytes as well as each item's character count. Follow its cursors,
/// not a guessed page size. Missing or inconsistent data leaves the original clipped page, never a fabricated join.
internal static class T3Read
{
    private const int ExtraPages = 32;

    public static async Task<(T3Page? Page, string Why)> Page(IT3Link link, string lane, JsonObject query, CancellationToken ct, string? anchor = null)
    {
        string id = query["threadId"]!.GetValue<string>();
        var got = await link.Look(lane, "t3_thread_read", query, ct).ConfigureAwait(false);
        if (got.Node is not JsonObject node) return (null, got.Why);
        var page = T3Wire.Read(node);
        if (page.Thread?.Id != id) return (null, "failed");
        if (page.More && (page.Next is not { } position || query["afterPosition"] is JsonValue at && position <= at.GetValue<int>()))
            return (null, "failed"); // a damaged cursor must not loop on the same page
        if (!T3Session.On) return (page, "");
        int left = ExtraPages;
        async Task<T3Page?> More(JsonObject args)
        {
            if (left-- <= 0 || !T3Session.On || ct.IsCancellationRequested) return null;
            var next = await link.Look(lane, "t3_thread_read", args, ct).ConfigureAwait(false);
            if (next.Node is not JsonObject answer) return null;
            var read = T3Wire.Read(answer);
            return read.Thread?.Id == id ? read : null;
        }

        // Only a saved, idle chat needs older pages to locate the previous answer. Never page through other chats.
        int start = 0;
        if (anchor is not null)
        {
            if (page.Thread.Active) return (page, "");
            while ((start = page.Items.FindLastIndex(i => i.Id == anchor)) < 0)
            {
                if (page.Earlier is not > 0 || page.Items.Count == 0) return (page, "");
                var args = T3History.ReadArgs(id);
                args["beforePosition"] = page.Earlier;
                if (await More(args).ConfigureAwait(false) is not { Items.Count: > 0 } older ||
                    older.Items[^1].Position >= page.Items[0].Position) return (page, "");
                page.Items.InsertRange(0, older.Items);
                page = page with { Earlier = older.Earlier };
            }
            start++;
        }

        for (int i = start; i < page.Items.Count && left > 0; i++)
        {
            var item = page.Items[i];
            if (!item.Truncated || !item.Done || item.Type is not ("user_message" or "assistant_message")) continue;
            var text = new StringBuilder(item.Text);
            int? offset = item.NextTextOffset;
            while (offset > 0 && offset == text.Length)
            {
                var args = new JsonObject
                {
                    ["threadId"] = id,
                    ["view"] = "messages",
                    ["itemId"] = item.Id,
                    ["textOffset"] = offset,
                    ["maxCharsPerItem"] = T3Chats.MaxChars,
                    ["limit"] = 1,
                };
                var next = await More(args).ConfigureAwait(false);
                var piece = next?.Items.FirstOrDefault();
                if (piece is null || piece.Id != item.Id || piece.Position != item.Position || piece.Type != item.Type ||
                    piece.Status != item.Status || piece.Text.Length == 0) break;
                text.Append(piece.Text);
                if (!piece.Truncated)
                {
                    page.Items[i] = item with { Text = text.ToString(), Truncated = false, NextTextOffset = null };
                    break;
                }
                offset = piece.NextTextOffset;
            }
        }
        return (page, "");
    }
}
