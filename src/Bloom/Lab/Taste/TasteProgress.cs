using System;
using System.Collections.Generic;

namespace Bloom.Lab;

/// How a step of the stage line stands.
internal enum TasteStepState
{
    Pending,
    Running,
    Done,
    Failed,
}

/// Where a Extract Taste run stands: the stage line (측정 → 쓰기 → 검사 → 고치기) with its ticks, the round the fixing is at and
/// what the gate last found. Stages finish in order, so `Finished` stages from the first are done. Fixing covers the AI's
/// corrected file and the check after it, round after round, until the gate passes or the rounds are used.
internal sealed record TasteProgress
{
    private const string StageKey = "stage", FixesKey = "fixes", ProblemsKey = "problems";

    private static readonly TasteStage[] Order = Enum.GetValues<TasteStage>();

    /// The stage under way, the one that failed or was stopped.
    public TasteStage? Running { get; init; }
    public TasteStage? FailedAt { get; init; }

    /// How many stages from the first are done.
    public int Finished { get; init; }

    /// Fix rounds begun so far, and what the gate found in the file as it is now (null before the first check).
    public int FixRound { get; init; }
    public int? Problems { get; init; }

    public static TasteProgress Start => new();

    /// A change to a finished canvas: measuring is behind, writing is next.
    public static TasteProgress Revising => new() { Finished = (int)TasteStage.Write };

    /// All stages done, as a finished run is shown.
    public static TasteProgress Complete(int fixRound, int? problems) =>
        new() { Finished = Order.Length, FixRound = fixRound, Problems = problems };

    public TasteProgress Begin(TasteStage stage) => this with { Running = stage, FailedAt = null };

    /// The running stage is done.
    public TasteProgress Finish() => Running is { } r ? this with { Finished = Math.Max(Finished, (int)r + 1), Running = null } : this;

    /// The running stage failed (or was stopped): it is the one marked.
    public TasteProgress Fail() => Running is { } r ? this with { FailedAt = r, Running = null } : this;

    public TasteProgress Checked(int problems) => this with { Problems = problems };

    public TasteProgress Fixing(int round) => this with { FixRound = round };

    public TasteStepState StateOf(TasteStage stage)
    {
        if (FailedAt == stage) return TasteStepState.Failed;
        if (Running == stage) return TasteStepState.Running;
        return (int)stage < Finished ? TasteStepState.Done : TasteStepState.Pending;
    }

    /// The words beside a stage: the fixing's round and what the gate said; null where there is nothing to say.
    public string? Note(TasteStage stage)
    {
        if (stage != TasteStage.Fix || StateOf(stage) == TasteStepState.Pending) return null;
        bool done = StateOf(stage) == TasteStepState.Done;
        if (FixRound == 0) return done && Problems == 0 ? Tr("고칠 것 없음", "Nothing to fix") : null;
        string rounds = Tr($"{FixRound}회차", $"repeat {FixRound}");
        if (!done || Problems is null) return rounds;
        return Problems == 0
            ? rounds + Tr(", 검사 통과", ", check passed")
            : rounds + Tr($", 문제 {Problems}개 남음", $", {Problems} problems left");
    }

    /// What a session keeps of it (LabSession.Options), written beside the session's other options.
    public void WriteTo(IDictionary<string, string> options)
    {
        options.Remove(StageKey);
        if ((FailedAt ?? Running) is { } at) options[StageKey] = at.ToString();
        options[FixesKey] = FixRound.ToString();
        if (Problems is { } n) options[ProblemsKey] = n.ToString();
        else options.Remove(ProblemsKey);
    }

    /// The progress a saved session shows: a finished one is all ticks, one that failed or was stopped marks its stage.
    public static TasteProgress From(LabSession s)
    {
        s.Options.TryGetValue(FixesKey, out string? fixes);
        s.Options.TryGetValue(ProblemsKey, out string? problems);
        int round = int.TryParse(fixes, out int r) ? r : 0;
        int? found = int.TryParse(problems, out int p) ? p : null;
        if (s.Status == LabStatus.Done) return Complete(round, found);
        var progress = new TasteProgress { FixRound = round, Problems = found };
        if (s.Status is LabStatus.Failed or LabStatus.Stopped && s.Options.TryGetValue(StageKey, out string? name) && Enum.TryParse(name, out TasteStage stage))
            return progress with { Finished = (int)stage, FailedAt = stage };
        return progress;
    }
}
