using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace Bloom.App;

/// The second pass over a problem report (after the profile, user, PC and e-mail pass): what the log holds besides them.
/// Paths outside the profile keep their drive or share marker and the file name, URLs lose their query and fragment, key-like
/// tokens and `key=value` secrets go, and a very long line (raw tool output) is cut.
internal static partial class ReportMask
{
    public const int LineMax = 300;

    private const string Part = @"[^\\/:*?""<>|\r\n]";

    // a drive path (\ or / or the doubled \\ of escaped text) or a share: directories, then the file name without spaces
    private static readonly Regex Paths = new(
        $@"(?<![A-Za-z0-9])(?<drive>[A-Za-z]:)[\\/]+(?<dirs>(?:{Part}+[\\/]+)+)(?<name>[^\s\\/:*?""<>|]*)"
        + $@"|(?<![\w:.\\/])\\\\+(?<unc>[^\s\\/:*?""'<>|]+)[\\/]+(?<udirs>(?:{Part}+[\\/]+)*)(?<uname>[^\s\\/:*?""<>|]+)",
        RegexOptions.CultureInvariant);

    // Even an idle maintenance log runs these four patterns. Keep it from warming up the
    // general regex interpreter and its optimizer just as the launcher is returning memory.
    [GeneratedRegex(@"(?<url>\b[a-z][a-z0-9+.\-]*://[^\s?#""'<>]*)[?#][^\s""'<>]*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Urls { get; }

    private const string SecretName = @"\b(?:authorization|cookie|api[_-]?key|(?:(?:access|refresh|id)[_-]?)?token|(?:client[_-]?)?secret|password|passwd|bearer)\b";

    // A header can hold several cookies or an authentication scheme and its credentials. A logged JSON
    // value or a command argument may be quoted, escaped or cut off. Keep the field name,
    // not the rest of that line. Only recognize switches at an argument boundary.
    [GeneratedRegex(
        @"(?<key>" + SecretName + @"[""']?[ \t]*[:=][ \t]*|(?<!\S)(?:/|--?)" + SecretName + @"[ \t]+)[^\r\n]+",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Fields { get; }

    [GeneratedRegex(@"(?<![\\/])(?<key>" + SecretName + @"[ \t]+)[^\s,;""'}]{6,}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Secrets { get; }

    // sk-… style keys, and 32+ character base64 / hex runs that mix in a digit
    [GeneratedRegex(@"(?<![A-Za-z0-9_\-])(?:sk-[A-Za-z0-9_\-]{16,}|(?=[A-Za-z0-9+_\-]*\d)[A-Za-z0-9+_\-]{32,}={0,2})", RegexOptions.CultureInvariant)]
    private static partial Regex Tokens { get; }

    // Scrub credentials before a diagnostic is saved, not just when a report is copied.
    // Keep the local log's file names, stack frames and line lengths for troubleshooting.
    internal static string Diagnostic(string text)
    {
        if (text.AsSpan().IndexOfAny('@', '\\', '/') >= 0)
            text = ProblemReport.Mask(text, Core.Paths.Home, Environment.UserName, Environment.MachineName);
        return Clean(text, report: false);
    }

    public static string Apply(string text) => Clean(text, report: true);

    private static string Clean(string text, bool report)
    {
        text = Urls.Replace(text, m => m.Groups["url"].Value + "?…");
        text = Fields.Replace(text, m => m.Groups["key"].Value + "…");
        // A directory called "Secret Project" is a path, not a key and its value.
        if (report) text = Paths.Replace(text, m => m.Groups["drive"].Success
            ? m.Groups["drive"].Value + @"\…\" + m.Groups["name"].Value
            : @"\\…\" + m.Groups["uname"].Value);
        text = Secrets.Replace(text, m => m.Groups["key"].Value + "…");
        text = Tokens.Replace(text, "…");
        return report ? string.Join("\n", text.Split('\n').Select(Cut)) : text;
    }

    private static string Cut(string line) => line.Length <= LineMax ? line : line[..LineMax].TrimEnd('\r') + "… (cut)";
}
