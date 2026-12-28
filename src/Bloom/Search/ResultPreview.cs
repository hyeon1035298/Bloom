using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Bloom.Search;

/// What stands beside the chosen result of a typed search (Ui\Preview\ResultPane.cs): a head, and under it only what is
/// set here, in this order. Made from what the app holds in memory (App\Engine\Engine.Preview.cs). A file has a preview
/// of its own (Detail).
internal sealed class ResultPreview
{
    public required IconSpec Icon;
    public required string Title;
    public string? About; // the faint line under the title
    public bool LargeIcon; // the icon stands large in the head, on no tile (an app's)

    /// An app's open windows, as pictures two in a line, under a header; a click goes to one.
    public readonly List<ResultItem> Windows = new();

    /// The one large thing: an answer, a question, a colour, an icon.
    public PreviewLead? Lead;

    /// Its own text on a card: a note's, a snippet's; a script's in the code font (Code).
    public string? Text;
    public bool Code;

    /// Plain words: what Enter does, what a command is for, what a setting changes.
    public string? Words;

    /// Small facts side by side, each a name and a value.
    public readonly List<(string label, string value)> Facts = new();

    /// What is in it, as cards with some of their text (notes), under a header.
    public string? CardsTitle;
    public readonly List<PreviewCard> Cards = new();

    /// What is in it, as rows under their headers (clips, timers, shortcuts); a click runs one.
    public readonly List<Section> Inside = new();

    /// The other things to do with it, as buttons under the last part.
    public List<ActionItem> Steps = new();

    /// The facts come last, under what is in it (an app's folder), not before.
    public bool FactsLast;

    /// Reads rows that are not at hand, the first of Inside once they are there (null: there are none). Asked when the
    /// preview has stood a moment: one that is passed by reads nothing.
    public Func<Task<Section?>>? Coming;

    public ResultPreview Fact(string label, string? value)
    {
        if (!string.IsNullOrEmpty(value)) Facts.Add((label, value));
        return this;
    }
}
