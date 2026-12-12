using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace Bloom.Board.OpenUi;

/// A rendered program's state (spec/language.md, sections 5.1 and 5.3): a flat map from `$name` to value, plus form
/// state, a form's fields under its name (page-level fields under their own name). A key still holding its declared
/// default is pristine, so a later parse may replace that default; a value the user or the host produced is never
/// overwritten by a default, and no key is ever deleted.
internal sealed class OpenUiStore
{
    private readonly OrderedDictionary<string, OpenUiValue> _state = new(StringComparer.Ordinal);
    private readonly HashSet<string> _pristine = new(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, OpenUiValue> Values => _state;

    public bool Contains(string key) => _state.ContainsKey(key);

    /// The stored value; Null when the key is absent.
    public OpenUiValue Get(string key) => _state.TryGetValue(key, out var value) ? value : OpenUiValue.Null;

    /// Stores a value. `pristine` marks a restored default (from @Reset) that a later parse may still replace.
    public void Set(string key, OpenUiValue value, bool pristine = false)
    {
        if (pristine) _pristine.Add(key);
        else _pristine.Remove(key);
        _state[key] = value;
    }

    /// Adopts the declared defaults and the host's persisted values. Persisted values win and are never pristine;
    /// a default fills a key with no value and replaces a pristine one.
    public void Initialize(IReadOnlyDictionary<string, OpenUiValue> defaults, IReadOnlyDictionary<string, OpenUiValue> persisted)
    {
        foreach (var (key, value) in persisted)
        {
            _pristine.Remove(key);
            _state[key] = value;
        }
        foreach (var (key, value) in defaults)
        {
            if (!_state.ContainsKey(key))
            {
                _state[key] = value;
                _pristine.Add(key);
            }
            else if (_pristine.Contains(key))
            {
                _state[key] = value;
            }
        }
    }

    /// The whole state as JSON, in key order.
    public JsonObject ToJson()
    {
        var json = new JsonObject();
        foreach (var (key, value) in _state) json[key] = OpenUiJson.ToJson(value);
        return json;
    }
}
