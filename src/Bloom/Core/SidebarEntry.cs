namespace Bloom.Core;

/// One of the sidebar's entries (Core\SidebarCommands.cs): a command of Bloom's or a small tool window, as the sidebar and
/// its tick list name and draw it.
internal readonly record struct SidebarEntry(string Id, string Title, char Glyph);
