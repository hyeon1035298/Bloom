using System.IO;
using Bloom.Core;

namespace Bloom.Lab;

/// Where a Extract Taste session keeps its files: the canvas in out\ (with a copy of the template's canvas.js, and nothing
/// else: the gate refuses other pictures there), the rest beside it.
internal static class TasteFiles
{
    public const string IndexName = "index.html";
    public const string SummaryName = "summary.json";
    public const string PreviewName = "preview.png";

    /// The folder in a round where the gate saves each piece's shot.
    public const string CheckDir = "check";

    /// A file in the check folder while its shots do not stand for the canvas: the gate has not shot every piece yet, or
    /// the canvas it shot was taken back.
    public const string UnfinishedMark = "unfinished";

    /// The template's files copied beside the canvas (Assets\Lab\taste in the output).
    private const string TemplateDir = @"Assets\Lab\taste";

    public static string Canvas(LabSession s) => Path.Combine(s.Folder, LabStore.OutputsDir, IndexName);

    public static string Summary(LabSession s) => Path.Combine(s.Folder, LabStore.OutputsDir, SummaryName);

    /// The canvas drawn by the browser; outside out\ so the gate never sees it.
    public static string Preview(LabSession s) => Path.Combine(s.Folder, PreviewName);

    /// Round 0 holds what measuring made (pictures, digest); round n ≥ 1 the gate's shots of the n-th check.
    public static string Round(LabSession s, int round) => Path.Combine(s.Folder, LabStore.RoundsDir, $"r{round:00}");

    public static string Template(string name) => Path.Combine(Paths.AppDir, TemplateDir, name);
}
