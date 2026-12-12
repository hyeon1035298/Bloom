using System.Globalization;
using System.Text.Json.Nodes;

namespace Bloom.Board.A2ui;

/// Where a value is evaluated: the data model, the data path relative paths start from (a list item's path inside a
/// template, else the root), the template index for @index, the catalog a call without its own catalogId resolves
/// to, whether the evaluation runs from a user action, and the culture the format functions use.
/// `CheckArgs` checks each call's arguments against its schema before running it (a call that did not pass the
/// surface validator, such as one inside a formatString template).
internal sealed record A2uiScope(
    JsonNode? Data,
    A2uiCatalogSet Catalogs,
    A2uiCatalog? Catalog,
    string Path = "",
    int? Index = null,
    bool UserActivation = false,
    bool CheckArgs = false,
    CultureInfo? Culture = null)
{
    /// The culture for formatNumber, formatCurrency, formatDate and pluralize; en-US unless the owner sets one.
    public CultureInfo FormatCulture => Culture ?? CultureInfo.GetCultureInfo("en-US");

    /// The absolute data path a binding's path names from here.
    public string Absolute(string path) => A2uiPointer.Resolve(Path, path);
}
