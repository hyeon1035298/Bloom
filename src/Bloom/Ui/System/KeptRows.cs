using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Bloom.Ui;

/// The rows of a list that is read again and again. One whose thing is still there stays the same element, so what is typed
/// on it and the keyboard stay too. `key`: what tells one thing from another. `on` holds nothing but the rows.
internal sealed class KeptRows<T, TRow>(Panel on, Func<T, string> key, Func<T, TRow> make, Action<TRow, T> show) where TRow : UIElement
{
    private Dictionary<string, TRow> rows = [];

    public int Count => rows.Count;

    public void Show(IEnumerable<T> things)
    {
        var now = new Dictionary<string, TRow>();
        var order = new List<TRow>();
        foreach (var thing in things)
        {
            string name = key(thing);
            if (now.ContainsKey(name)) continue;
            var row = rows.GetValueOrDefault(name) ?? make(thing);
            show(row, thing);
            now[name] = row;
            order.Add(row);
        }
        foreach (var gone in rows.Values.Except(order).ToList()) on.Children.Remove(gone);
        rows = now;
        for (int i = 0; i < order.Count; i++) Place(order[i], i);
    }

    private void Place(TRow row, int at)
    {
        int stands = on.Children.IndexOf(row);
        if (stands == at) return;
        var held = row.IsKeyboardFocusWithin ? Keyboard.FocusedElement : null;
        if (stands >= 0) on.Children.RemoveAt(stands);
        on.Children.Insert(at, row);
        held?.Focus(); // it lost the keyboard as it moved
    }
}
