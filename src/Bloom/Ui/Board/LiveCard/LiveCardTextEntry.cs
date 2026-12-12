using System;
using System.Windows.Controls;

namespace Bloom.Ui.Board;

/// One box a live card's user types in (an Input or a DatePicker) and where its text goes: Dirty from the first key
/// after the box last matched the state until that text is written (LiveCardView writes it 400 ms after the last key,
/// when the box loses the focus, on Enter in a one-line box, and before a button runs).
internal sealed class LiveCardTextEntry
{
    private readonly Func<string> read;
    private readonly Action<string> put;

    public LiveCardTextEntry(string statementId, string? binding, Control box, Func<string> read, Action<string> put)
    {
        StatementId = statementId;
        Binding = binding;
        Box = box;
        this.read = read;
        this.put = put;
    }

    /// The statement the box was built for.
    public string StatementId { get; }

    /// The $variable (or form field) its value is bound to; null when it has nowhere to write (the box is read-only).
    public string? Binding { get; }

    public Control Box { get; }

    /// Typed and not yet written.
    public bool Dirty { get; set; }

    /// True while the box is being given a text from the state (its change is not typing).
    public bool Setting { get; private set; }

    /// A DatePicker's check: the text to write (ISO 8601) or null with the problem shown; null for an Input.
    public Func<string, string?>? Normalize { get; init; }

    /// Shows or hides the line under the box that says why a text was not written.
    public Action<string?>? ShowProblem { get; init; }

    public string Text => read();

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
