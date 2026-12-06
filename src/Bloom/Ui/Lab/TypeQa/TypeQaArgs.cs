using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Lab;

namespace Bloom.Ui;

/// The type-qa command line from the start panel's answers, as the skill's procedure builds it: the mode and its files,
/// then for each question that applies (in asking order) the option its answer names. A choice's option flag goes in as
/// it is written, unless it holds a value the user types ("…" or "<…>"), which its own input question supplies; an
/// input question adds its flag and the typed value (the text question its text file). Nothing else is added.
internal static class TypeQaArgs
{
    /// Answer keys: a choice answer is its option value, the multi answer the picked values joined by Separator, an
    /// input answer the typed text. They are the question ids.
    public const string Made = "made", Size = "size", Traits = "traits", TextId = "text";

    public const char Separator = ',';

    /// An input whose number kind is this may stay empty (the track: "모르면 비워 둔다").
    private const string OptionalNumber = "real";

    /// `files`: the mode's input files in order; `textFile`: the text answer written to a file.
    public static List<string> Build(string mode, TypeQaQuestions? questions, IReadOnlyDictionary<string, string> answers, IReadOnlyList<string> files, string textFile)
    {
        var args = new List<string> { mode };
        args.AddRange(files.Take(TypeQaMode.Files(mode)));
        if (!TypeQaMode.Asks(mode) || questions is null) return args;
        foreach (var q in Applying(questions, answers))
        {
            answers.TryGetValue(q.Id, out string? answer);
            switch (q.Kind)
            {
                case TypeQaQuestion.Choice:
                    if (q.Options.FirstOrDefault(o => o.Value == answer) is { } picked) AddFlag(args, picked.Flag);
                    break;
                case TypeQaQuestion.Multi:
                    var values = Picked(answer);
                    foreach (var o in q.Options.Where(o => values.Contains(o.Value))) AddFlag(args, o.Flag);
                    break;
                case TypeQaQuestion.Input when q.Flag is { Length: > 0 } flag:
                    string value = q.Id == TextId ? textFile : (answer ?? "").Trim();
                    if (value.Length == 0) break;
                    args.Add(flag);
                    args.Add(value);
                    break;
            }
        }
        return args;
    }

    /// The first question that applies and is not answered yet (its text, as the engine words it), or null.
    public static string? Missing(TypeQaQuestions questions, IReadOnlyDictionary<string, string> answers)
    {
        foreach (var q in Applying(questions, answers))
        {
            answers.TryGetValue(q.Id, out string? answer);
            bool empty = string.IsNullOrWhiteSpace(answer);
            if (q.Kind == TypeQaQuestion.Choice && (empty || q.Options.All(o => o.Value != answer))) return q.Text;
            if (q.Kind == TypeQaQuestion.Input && empty && q.Num != OptionalNumber) return q.Text;
        }
        return null;
    }

    /// The questions asked after these answers, in asking order.
    public static IEnumerable<TypeQaQuestion> Applying(TypeQaQuestions questions, IReadOnlyDictionary<string, string> answers)
    {
        answers.TryGetValue(Made, out string? made);
        answers.TryGetValue(Size, out string? size);
        answers.TryGetValue(Traits, out string? traits);
        var picked = Picked(traits);
        return questions.Questions.Where(q => q.Applies(made, size, picked));
    }

    /// The values of a multi answer.
    public static HashSet<string> Picked(string? answer) =>
        (answer ?? "").Split(Separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.Ordinal);

    private static void AddFlag(List<string> args, string flag)
    {
        if (flag.Length == 0 || flag.Contains('…') || flag.Contains('<')) return;
        args.AddRange(flag.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}
