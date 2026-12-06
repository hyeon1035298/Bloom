using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Bloom.Core;
using Bloom.Lab;

namespace Bloom.Ui;

/// What a type-qa session keeps in its session.json besides the inputs: the mode and the answers in Options, one
/// LabResult per measured round (Name rNN, Path its report.json, Note the picture it measured, both relative to the
/// session folder) and the round each correction started from. Reopening reads the rounds back from these.
internal static class TypeQaSessionState
{
    public const string ModeKey = "mode", AnswerPrefix = "q.", FromPrefix = "from.";

    /// The text answer's file in the session's in\ folder (one line per text line, UTF-8).
    public const string TextFile = "text.txt";

    public static string Mode(LabSession s) => s.Options.TryGetValue(ModeKey, out string? m) ? m : TypeQaMode.Glyphs;

    /// The answers by question id.
    public static Dictionary<string, string> Answers(LabSession s) => s.Options
        .Where(o => o.Key.StartsWith(AnswerPrefix, StringComparison.Ordinal))
        .ToDictionary(o => o.Key[AnswerPrefix.Length..], o => o.Value, StringComparer.Ordinal);

    public static void SetAnswers(LabSession s, string mode, IReadOnlyDictionary<string, string> answers)
    {
        foreach (string key in s.Options.Keys.Where(k => k.StartsWith(AnswerPrefix, StringComparison.Ordinal)).ToList()) s.Options.Remove(key);
        s.Options[ModeKey] = mode;
        foreach (var (id, value) in answers) s.Options[AnswerPrefix + id] = value;
    }

    public static string Full(LabSession s, string relative) => Path.GetFullPath(Path.Combine(s.Folder, relative));

    public static string TextPath(LabSession s) => Path.Combine(s.Folder, LabStore.InputsDir, TextFile);

    /// The input files (full paths) in the order the mode takes them.
    public static List<string> Files(LabSession s) => s.Inputs.Select(i => Full(s, i)).ToList();

    /// The folder of round `n`.
    public static string RoundDir(LabSession s, int n) => Path.Combine(s.Folder, LabStore.RoundsDir, TypeQaRounds.Name(n));

    /// Records a measured round (replacing an earlier record of the same number).
    public static void AddRound(LabSession s, int n, int from, string report, string picture)
    {
        string name = TypeQaRounds.Name(n);
        s.Results.RemoveAll(r => r.Name == name);
        s.Results.Add(new LabResult(name, Path.GetRelativePath(s.Folder, report), n, Path.GetRelativePath(s.Folder, picture)));
        if (from >= 0) s.Options[FromPrefix + n.ToString(CultureInfo.InvariantCulture)] = from.ToString(CultureInfo.InvariantCulture);
    }

    /// The session's rounds whose reports can still be read, by number.
    public static List<TypeQaRound> Rounds(LabSession s)
    {
        var rounds = new List<TypeQaRound>();
        foreach (var r in s.Results.Where(r => r.Name == TypeQaRounds.Name(r.Round)).OrderBy(r => r.Round))
        {
            string report = Full(s, r.Path);
            try
            {
                int from = s.Options.TryGetValue(FromPrefix + r.Round.ToString(CultureInfo.InvariantCulture), out string? f)
                    && int.TryParse(f, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : -1;
                rounds.Add(new TypeQaRound(r.Round, from, report, Full(s, r.Note ?? ""), TypeQaReport.Load(report)));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                Log.Error("type-qa round", e);
            }
        }
        return rounds;
    }

    /// The result round's index in `rounds` (TypeQaRounds.Best over their 수정), -1 when there are none.
    public static int Best(IReadOnlyList<TypeQaRound> rounds) => TypeQaRounds.Best(rounds.Select(r => (int?)r.Parsed.Fixes).ToList());
}
