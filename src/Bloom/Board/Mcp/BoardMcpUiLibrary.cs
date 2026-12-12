using System;
using System.Text;
using System.Text.Json.Nodes;
using Bloom.Board.OpenUi;

namespace Bloom.Board.Mcp;

/// The guide to writing live cards that board_ui_library answers with and the board AI's system prompt carries, made
/// from Bloom's library file (BloomBoardLibrary): how a program is written, then every component's signature. Built
/// once and kept, as the library never changes while Bloom runs.
internal static class BoardMcpUiLibrary
{
    private static readonly Lazy<string> Built = new(Build);

    /// The guide text.
    public static string Guide() => Built.Value;

    /// board_ui_library's answer.
    public static BoardMcpUiGuide Answer() => new(BloomBoardLibrary.Id, Guide());

    private static string Build()
    {
        var text = new StringBuilder();
        text.Append("Live cards are OpenUI Lang programs (library ").Append(BloomBoardLibrary.Id).Append("): one `name = expression` statement per line, ");
        text.Append("starting with `root = Stack([...])`. Arguments are positional; skip one with null. `$name = value` declares state, ");
        text.Append("@Set($name, value), @Reset($name), @OpenUrl(url), @CopyToClipboard(text) and @ToAssistant(message) are actions.\n");
        text.Append("Components:\n");
        if (BloomBoardLibrary.Spec()["components"] is JsonObject components)
        {
            foreach (var (_, component) in components)
            {
                if (component?["signature"] is JsonValue signature && signature.TryGetValue(out string? line)) text.Append(line).Append('\n');
            }
        }
        return text.ToString();
    }
}
