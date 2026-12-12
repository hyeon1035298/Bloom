using System;
using System.Windows.Controls;

namespace Bloom.Ui.Board;

/// One box a live card's user types in (a TextField or a DateTimeInput) and where its text goes: Dirty from the first
/// key after the box last matched the data model until that text is written (A2uiView writes it 400 ms after the last
/// key, when the box loses the focus, on Enter in a one-line box, and before a button runs).
internal sealed class A2uiTextEntry
{
    private readonly Func<string> read;
    private readonly Action<string> put;

    public A2uiTextEntry(string nodeId, string? path, Control box, Func<string> read, Action<string> put)
    {
        NodeId = nodeId;
        Path = path;
        Box = box;
        this.read = read;
        this.put = put;
    }

    /// The node the box was built for (a template's copy has its own).
    public string NodeId { get; }

    /// The absolute data path its value is bound to; null when it has nowhere to write (the box is read-only).
    public string? Path { get; }

    public Control Box { get; }

    /// Typed and not yet written.
    public bool Dirty { get; set; }

    /// True while the box is being given a text from the data model (its change is not typing).
    public bool Setting { get; private set; }

    /// A DateTimeInput's check: the text to write (ISO 8601) or null with the problem shown; null for a TextField.
    public Func<string, string?>? Normalize { get; init; }

    /// Shows or hides the line under the box that says why a text was not written.
    public Action<string?>? ShowProblem { get; init; }

    public string Text => read();

    /// The box shows `text` from the data model; not typing.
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
