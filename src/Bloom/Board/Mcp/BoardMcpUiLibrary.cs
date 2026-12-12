using System;
using System.Text;
using System.Text.Json.Nodes;
using Bloom.Board.OpenUi;

namespace Bloom.Board.Mcp;

/// The guide to writing live cards that board_ui_library answers with and the board AI's system prompt carries. The
/// language's rules, built-in functions and actions, how to edit and the example are written here; the components (by
/// group, each group's notes), the library's own functions and actions come from Bloom's library file
/// (BloomBoardLibrary), signatures as written there. Built once and kept, as the library never changes while Bloom runs.
internal static class BoardMcpUiLibrary
{
    /// The guide's example: a checklist whose progress counts the ticked items, a note and an agent button.
    public const string Example = """
        root = Stack([bar, list, note, btns])
        $done = {batteries: true}
        bar = Progress(@CountChecked($done), 3, "Done")
        list = CheckBoxGroup("done", [a, b, c], null, $done)
        a = CheckBoxItem("Charge the batteries", "", "batteries")
        b = CheckBoxItem("Book the studio", "", "studio")
        c = CheckBoxItem("Print the shot list", "", "shots")
        note = FormControl("Note", TextArea("note", "Anything to remember"))
        btns = Buttons([Button("Plan the rest", @ToAssistant("Plan the tasks that are left"), "primary"), Button("Clear all", @Set($done, {}))])
        """;

    /// Between a signature and its description.
    private const string Dash = " — ";

    /// What marks a function or action call in a program.
    private const string CallMark = "@";

    private const string Syntax = """
        ## Syntax
        1. A statement is `name = Expression`. The entry is the statement named root, `root = Stack(...)`. Write it near the top, after the `$` state declarations if you like, so the card shows while it is written.
        2. Expressions: strings ("..."), numbers, true, false, null, arrays [...], objects {key: value}, component calls Name(arg1, arg2), references to other statements.
        3. Arguments are positional. Leave optional ones off the end, or pass null to skip one.
        4. Every statement must be reachable from root. Unreachable ones are dropped.
        5. `$name = default` declares state the user or an action changes. A prop marked $binding reads and writes it. An undeclared $name starts as null.
        6. Operators: + - * / %, == != > < >= <=, && || !, `cond ? a : b`, `a.b` (on an array: that field of every element), `a[0]`.
        7. Strings use double quotes with backslash escapes.
        """;

    private const string BuiltInFunctions = """
        ## Functions
        @Count(array) → number
        @First(array), @Last(array) → value
        @Sum(array), @Avg(array), @Min(array), @Max(array) → number
        @Filter(array, field, op, value) → array — op: "==" "!=" ">" "<" ">=" "<=" "contains".
        @Sort(array, field, direction?) → array — direction "asc" or "desc".
        @Round(number, decimals?), @Abs(number), @Floor(number), @Ceil(number) → number
        @Each(array, varName, template) → array — template once per element, e.g. Stack(@Each(rows, "r", TextContent(r.title))).
        """;

    private const string BuiltInActions = """
        ## Actions
        Pass one action bare: Button("Ask", @ToAssistant("Tell me more")). Put several in Action([...]). They run in order.
        @Set($variable, value) — Writes state on the card. No one is called.
        @Reset($a, $b) — Puts state back to its declared default.
        @ToAssistant(message, context?) — Sends message, the optional context and every field value of the card to you as a new turn. message is shown as the user's words.
        @OpenUrl(url) — Opens an http or https link in the browser. Use it for video and audio too. Nothing plays inside a card.
        """;

    private const string Editing = """
        ## Editing a card
        To change a card, send only the statements that change. The same name replaces, a new name is added, `name = null` removes. Statements root no longer reaches are dropped. Do not send the whole program again. What the user filled in is kept. To write a value, send state such as {"$done": {"concept": true}}.
        """;

    private static readonly Lazy<string> Built = new(Build);

    /// The guide text.
    public static string Guide() => Built.Value;

    /// board_ui_library's answer.
    public static BoardMcpUiGuide Answer() => new(BloomBoardLibrary.Id, Guide());

    private static string Build()
    {
        var spec = BloomBoardLibrary.Spec();
        var text = new StringBuilder();
        text.Append("Live cards are written in OpenUI Lang (library ").Append(BloomBoardLibrary.Id).Append("). A program is plain text, one statement per line.\n\n");
        Line(text, Syntax).Append('\n');
        text.Append("## Components\n");
        var components = spec["components"] as JsonObject;
        foreach (var group in spec["componentGroups"] as JsonArray ?? [])
        {
            text.Append("### ").Append(Str(group?["name"])).Append('\n');
            foreach (var name in group?["components"] as JsonArray ?? [])
            {
                if (components?[Str(name)] is JsonObject component) Entry(text, "", component);
            }
            foreach (var note in group?["notes"] as JsonArray ?? []) text.Append(Str(note)).Append('\n');
            text.Append('\n');
        }
        Line(text, BuiltInFunctions);
        foreach (var (_, function) in spec["functions"] as JsonObject ?? []) Entry(text, CallMark, function as JsonObject);
        text.Append('\n');
        Line(text, BuiltInActions);
        foreach (var (_, action) in spec["actions"] as JsonObject ?? []) Entry(text, CallMark, action as JsonObject);
        text.Append('\n');
        Line(text, Editing).Append('\n');
        text.Append("## Example\n").Append(Example.ReplaceLineEndings("\n"));
        return text.ToString();
    }

    /// One signature line: the signature as the library writes it, then its description when it has one.
    private static void Entry(StringBuilder text, string mark, JsonObject? entry)
    {
        if (entry is null || Str(entry["signature"]) is not { Length: > 0 } signature) return;
        text.Append(mark).Append(signature);
        if (Str(entry["description"]) is { Length: > 0 } description) text.Append(Dash).Append(description);
        text.Append('\n');
    }

    private static StringBuilder Line(StringBuilder text, string block) => text.Append(block.ReplaceLineEndings("\n")).Append('\n');

    private static string Str(JsonNode? node) => node is JsonValue value && value.TryGetValue(out string? s) ? s : "";
}
