using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows.Media;
using Bloom.Board.A2ui;

namespace Bloom.Ui.Board;

/// What every live card view of one owner (a board window's canvas, the AI chat) draws with: the catalogs the surfaces
/// resolve against, the basic catalog's icons as frozen geometries (the table read on the first icon, each path parsed
/// once), the seam for links and the clipboard, and the culture the format functions use. The owner keeps it while its
/// views live; nothing here is process-wide.
internal sealed class A2uiKit
{
    private readonly Dictionary<string, Geometry?> icons = new(StringComparer.Ordinal);
    private JsonObject? iconPaths;

    public A2uiKit(IA2uiShell? shell = null)
    {
        Catalogs = A2uiCatalogSet.BuiltIn();
        Shell = shell ?? new A2uiShell();
    }

    public A2uiCatalogSet Catalogs { get; }

    /// Links and the clipboard (QA puts a recorder here).
    public IA2uiShell Shell { get; set; }

    /// formatNumber, formatDate and pluralize follow the user's own settings.
    public static CultureInfo Culture => CultureInfo.CurrentCulture;

    /// The basic catalog's icon `name` in its 24 by 24 box; null for a name the table does not have.
    public Geometry? Icon(string? name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        if (icons.TryGetValue(name, out var known)) return known;
        iconPaths ??= A2uiResources.IconPaths();
        var geometry = A2uiJson.AsString(iconPaths[name]) is { } data ? PathOf(data) : null;
        icons[name] = geometry;
        return geometry;
    }

    /// SVG path data (the table's, or an agent's own svgPath) filled nonzero as SVG fills it, frozen; null when it does
    /// not parse.
    public static Geometry? PathOf(string data)
    {
        try
        {
            // "F1" is the path language's nonzero fill; without it a path is filled even-odd
            var geometry = Geometry.Parse("F1 " + data);
            geometry.Freeze();
            return geometry;
        }
        catch (Exception e) when (e is FormatException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }
}
