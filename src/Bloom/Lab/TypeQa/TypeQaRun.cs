using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Bloom.Lab;

/// One type-qa run through the engine: its exit code (0 done, 1 tool error, 2 input error, 3 segmentation stopped), what
/// it printed, and its report folder with summary.md and report.json when they were written (null otherwise).
internal sealed record TypeQaRun(int ExitCode, string Stdout, string Stderr, string OutDir, string? Summary, string? Report)
{
    public const int Done = 0, ToolError = 1, InputError = 2, Stopped = 3;

    public const string SummaryFile = "summary.md", ReportFile = "report.json";

    private const string OutOption = "--out";

    public bool Ok => ExitCode == Done;

    /// The engine's arguments: `run`, the type-qa arguments as given, then --out. The report folder is the caller's
    /// `outDir` only, so arguments that name one already are refused.
    public static IReadOnlyList<string> Arguments(IReadOnlyList<string> args, string outDir)
    {
        if (args.Count == 0) throw new ArgumentException("type-qa needs a mode", nameof(args));
        if (args.Any(a => a == OutOption || a.StartsWith(OutOption + "=", StringComparison.Ordinal)))
            throw new ArgumentException("the report folder is given as outDir", nameof(args));
        return ["run", .. args, OutOption, outDir];
    }

    /// The run's result as read back from its folder.
    public static TypeQaRun Read(int exitCode, string stdout, string stderr, string outDir)
    {
        string summary = Path.Combine(outDir, SummaryFile), report = Path.Combine(outDir, ReportFile);
        return new TypeQaRun(exitCode, stdout, stderr, outDir, File.Exists(summary) ? summary : null, File.Exists(report) ? report : null);
    }
}
