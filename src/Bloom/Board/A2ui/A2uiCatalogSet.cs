using System;
using System.Collections.Generic;

namespace Bloom.Board.A2ui;

/// The catalogs a renderer supports, by id. Bloom's set is the basic catalog and the board catalog, read fresh by
/// BuiltIn(); the owner keeps the set for as long as its surfaces live (no process-wide cache).
internal sealed class A2uiCatalogSet
{
    private readonly Dictionary<string, A2uiCatalog> _byId = new(StringComparer.Ordinal);

    /// The basic catalog and the board catalog.
    public static A2uiCatalogSet BuiltIn() => new A2uiCatalogSet().Add(A2uiCatalog.Basic()).Add(A2uiCatalog.Board());

    /// Adds a catalog under its own id, or under `id` when given (a second name for the same catalog).
    public A2uiCatalogSet Add(A2uiCatalog catalog, string? id = null)
    {
        _byId[id ?? catalog.Id] = catalog;
        return this;
    }

    public A2uiCatalog? Find(string? id) => id is not null && _byId.TryGetValue(id, out var catalog) ? catalog : null;

    public IEnumerable<A2uiCatalog> All => _byId.Values;
}
