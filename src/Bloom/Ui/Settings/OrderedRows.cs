using System;
using System.Collections.Generic;

namespace Bloom.Ui;

/// A settings list whose lines the user puts in order (검색 결과 순서): the lines as drawn with their keys, and how a key
/// moves, dragged to go before a place or one place up (-1) or down (+1). Made again at each build of the page; `Id` tells
/// such lists apart.
internal sealed class OrderedRows(string id, Action<string, int> moveTo, Action<string, int> step)
{
    public string Id { get; } = id;

    public List<(Row row, string key)> Rows { get; } = new();

    public void MoveTo(string key, int before) => moveTo(key, before);

    public void Step(string key, int d) => step(key, d);
}
