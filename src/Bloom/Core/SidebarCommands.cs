using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.Core;

/// The entries of the launcher's sidebar between Home and the Bloom group: one ordered list of ids
/// (Settings.SidebarCommands), the first `Top` of them under Home and the rest under the 도구 heading. An entry that cannot
/// be offered now (its feature switched off, its add-on missing) is not drawn but keeps its place for when it can.
internal static class SidebarCommands
{
    /// How many places of the list stand right under Home, before the heading.
    public const int Top = 2;

    private static readonly string[] Default =
    [
        "cmd:ai", "cmd:board", "cmd:timer", "cmd:calendar", "cmd:notes", "cmd:clipboard", "cmd:files", "cmd:color",
        "cmd:system", "cmd:player",
    ];

    /// The tool windows no command opens, by their key (Ui\Tools\ToolDock.Kinds).
    private static readonly string[] Tools = ["calc", "keys"];

    /// The list, in its order, with the entries that cannot be offered now.
    public static List<string> Ids => [.. (Settings.Current.SidebarCommands ?? [.. Default]).Distinct()];

    public static bool Has(string id) => Ids.Contains(id);

    /// Whether `id` is a tool window's key, not a command.
    public static bool IsTool(string id) => Tools.Contains(id);

    /// What the tick list lets one put on or off, in Bloom's order: the commands the home's block offers, then the tool
    /// windows without one, which go with the feature the 도구 menu goes with.
    public static List<SidebarEntry> Offered() =>
    [
        .. HomeCommands.Offered().Select(e => new SidebarEntry(e.Id, TitleOf(e), GlyphOf(e))),
        .. ToolDock.Kinds.Where(k => IsTool(k.key) && Features.Shows("cmd:tools")).Select(k => new SidebarEntry(k.key, k.name, k.glyph)),
    ];

    /// What is drawn of the list's first places (`top`), or of the ones after them.
    public static List<SidebarEntry> Shown(bool top)
    {
        var offered = Offered();
        return [.. (top ? Ids.Take(Top) : Ids.Skip(Top)).SelectMany(id => offered.Where(e => e.Id == id))];
    }

    /// Entry `id` at the end of the list (`on`) or off it.
    public static void Set(string id, bool on)
    {
        var ids = Ids;
        if (ids.Contains(id) == on || on && !Offered().Exists(e => e.Id == id)) return;
        if (on) ids.Add(id);
        else ids.Remove(id);
        Save(ids);
    }

    /// Entry `id` before `beforeId` (null: after the last).
    public static void MoveBefore(string id, string? beforeId)
    {
        var ids = Ids;
        if (id == beforeId || !ids.Remove(id)) return;
        int at = beforeId is null ? -1 : ids.IndexOf(beforeId);
        ids.Insert(at < 0 ? ids.Count : at, id);
        Save(ids);
    }

    /// A list that is the default is not kept: the settings file is as if never edited.
    private static void Save(List<string> ids)
    {
        Settings.Current.SidebarCommands = ids.SequenceEqual(Default) ? null : ids;
        Settings.Save();
    }

    /// The sidebar's name for a command: the AI chat opens the launcher's own from there, 빠른 AI, and not the chat window
    /// the command opens elsewhere.
    private static string TitleOf(SysEntry command) => command.Id == "cmd:ai" ? Tr("빠른 AI", "Quick AI") : command.Title;

    /// A command's own symbol, but for the AI chat, whose sparkle is drawn for a tile.
    private static char GlyphOf(SysEntry command) => command.Id == "cmd:ai" ? G.Chat : command.Glyph;
}
