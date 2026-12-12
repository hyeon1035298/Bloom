using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Bloom.Board.OpenUi;

/// The streaming parser (spec/language.md, section 4): text arrives in chunks and every chunk gives a usable
/// program. Statements a depth-zero newline has completed are parsed once and kept; the pending tail is closed
/// automatically and parsed again with each chunk. A pending statement adds a new name at once, but replaces an
/// existing one only once it no longer needs closing, until the stream ends: End parses exactly what a batch parse
/// of the whole text would, so streaming equals parsing.
internal sealed class OpenUiStream
{
    private readonly OpenUiLibrary _library;
    private readonly StringBuilder _buffer = new();
    private readonly OrderedDictionary<string, OpenUiStatement> _completed = new(StringComparer.Ordinal);
    private string _prepared = "";
    private int _completedEnd;
    private int _completedCount;

    public OpenUiStream(OpenUiLibrary library) => _library = library;

    /// Adds a chunk and returns the program so far.
    public OpenUiProgram Push(string chunk)
    {
        _buffer.Append(chunk);
        return Result(false);
    }

    /// Ends the stream and returns the final program (no-root and enum checks run now).
    public OpenUiProgram End() => Result(true);

    private OpenUiProgram Result(bool complete)
    {
        string raw = _buffer.ToString();
        return OpenUiParser.Guard(_library, raw, complete, () => Parse(raw, complete));
    }

    private OpenUiProgram Parse(string raw, bool complete)
    {
        Refresh(raw);
        int pendingStart = _completedEnd;
        foreach (int end in OpenUiStatements.CompletedEnds(_prepared, _completedEnd))
        {
            Add(_prepared[pendingStart..end]);
            pendingStart = end;
            _completedEnd = end;
        }
        string pending = OpenUiCoercion.JsTrim(_prepared[pendingStart..]);
        if (pending.Length == 0)
        {
            if (_completed.Count == 0) return OpenUiParser.Empty(_library, !complete, complete && _prepared.Length > 0);
            return OpenUiParser.Build(_library, _completed, false);
        }

        var (closed, incomplete) = OpenUiStatements.AutoClose(pending);
        var raws = OpenUiStatements.Split(OpenUiLexer.Tokenize(closed));
        OpenUiParser.CheckCount(_completedCount + raws.Count);
        if (raws.Count == 0)
        {
            if (_completed.Count == 0) return OpenUiParser.Empty(_library, incomplete || !complete, complete);
            return OpenUiParser.Build(_library, _completed, incomplete);
        }
        var all = new OrderedDictionary<string, OpenUiStatement>(_completed, StringComparer.Ordinal);
        var pendingStatements = new HashSet<OpenUiStatement>();
        foreach (var s in raws)
        {
            if (!complete && incomplete && _completed.ContainsKey(s.Id)) continue;
            var statement = OpenUiStatement.From(s);
            all[s.Id] = statement;
            pendingStatements.Add(statement);
        }
        return OpenUiParser.Build(_library, all, incomplete, complete ? null : GrowingName(raw, pending), pendingStatements);
    }

    /// Prepares the whole buffer again. When the completed prefix changed (a fence opened and shifted the text),
    /// the completed statements are parsed again from the start.
    private void Refresh(string raw)
    {
        string next = OpenUiText.Prepare(raw);
        if (!next.AsSpan().StartsWith(_prepared.AsSpan(0, _completedEnd), StringComparison.Ordinal))
        {
            _completedEnd = 0;
            _completed.Clear();
            _completedCount = 0;
        }
        _prepared = next;
    }

    private void Add(string text)
    {
        string trimmed = OpenUiCoercion.JsTrim(text);
        if (trimmed.Length == 0) return;
        foreach (var raw in OpenUiStatements.Split(OpenUiLexer.Tokenize(trimmed)))
        {
            _completed[raw.Id] = OpenUiStatement.From(raw);
            _completedCount++;
        }
        OpenUiParser.CheckCount(_completedCount);
    }

    /// A `$name` that ends the raw text and may still be growing (`$d` of `$dishes`), unless the pending text
    /// already holds the same name in full.
    private static string? GrowingName(string raw, string pending)
    {
        int i = raw.Length;
        while (i > 0 && OpenUiLexer.IsNamePart(raw[i - 1])) i--;
        if (i == raw.Length || i == 0 || raw[i - 1] != '$' || !OpenUiLexer.IsNameStart(raw[i])) return null;
        string tail = raw[(i - 1)..];
        if (!pending.EndsWith(tail, StringComparison.Ordinal)) return null;
        string before = pending[..^tail.Length];
        for (int at = before.IndexOf(tail, StringComparison.Ordinal); at >= 0; at = before.IndexOf(tail, at + 1, StringComparison.Ordinal))
        {
            int after = at + tail.Length;
            if (after >= before.Length || !OpenUiLexer.IsNamePart(before[after])) return null;
        }
        return tail;
    }
}
