using System;
using System.Collections.Generic;
using System.Windows.Controls;

namespace Bloom.Ui.Board;

/// One box a live card's user types in (an Input, a TextArea or a DatePicker) and where its text goes: Dirty from the
/// first key after the box last matched the state until that text is written (LiveCardView writes it 400 ms after the
/// last key, when the box loses the focus, on Enter in a one-line box, and before a button runs).
internal sealed class LiveCardTextEntry
{
    private readonly Func<string> read;
    private readonly Action<string> put;
    private readonly HashSet<string> names;

    /// `key`: where the value is stored (the $variable, or the form and the field name), which a rebuilt box of the same
    /// value is found by. `names`: what else finds it (its field name, its statement, its component).
    public LiveCardTextEntry(string key, IEnumerable<string> names, Control box, Func<string> read, Action<string> put)
    {
        Key = key;
        this.names = new HashSet<string>(names, StringComparer.Ordinal) { key };
        Box = box;
        this.read = read;
        this.put = put;
    }

    /// Where the value is stored: the $variable, or the form and the field name.
    public string Key { get; }

    public Control Box { get; }

    /// Stores a text in the session; false when it was refused. Null when the box has nowhere to write (read-only).
    public Func<string, bool>? Write { get; init; }

    /// Typed and not yet written.
    public bool Dirty { get; set; }

    /// True while the box is being given a text from the state (its change is not typing).
    public bool Setting { get; private set; }

    /// A DatePicker's check: the text to write (ISO 8601) or null with the problem shown; null for a text box.
    public Func<string, string?>? Normalize { get; init; }

    /// Shows or hides the line under the box that says why a text was not written.
    public Action<string?>? ShowProblem { get; init; }

    public string Text => read();

    /// True when `name` is its key, its field name, its statement or its component.
    public bool Answers(string name) => names.Contains(name);

    /// The box shows `text` from the state; not typing.
    public void Set(string text)
    {
        if (read() == text) return;
        Setting = true;
        try
        {
            put(text);
        }
        finally
        {
            Setting = false;
        }
    }

    /// What was typed put back in a box built anew (the view was rebuilt under it): Dirty again, the caret at its end.
    public void Restore(string text)
    {
        Set(text);
        Dirty = true;
        if (Box is TextBox t) t.CaretIndex = t.Text.Length;
    }
}
