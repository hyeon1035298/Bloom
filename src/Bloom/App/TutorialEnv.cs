using System.Collections.Generic;
using System.Linq;
using Bloom.Core;

namespace Bloom.App;

/// What the tutorial found on this PC. Pages read this instead of probing, so QA can show any state.
internal sealed record TutorialEnv
{
    public bool Claude { get; init; }
    public bool Codex { get; init; }
    public bool Omp { get; init; }
    public bool T3 { get; init; }
    public bool Everything { get; init; }
    public bool AdminOffered { get; init; }
    public bool AddonsOffered { get; init; }
    /// 디자인 실험실 is switched on (Settings.LabOn).
    public bool LabOn { get; init; } = true;
    /// QA pictures: the hero keeps its poster, nothing is fetched, nothing animates.
    public bool Still { get; init; }

    /// QA: made-up rows of the AI tools' installation in place of this PC's.
    public AiSetup? Setup { get; init; }

    /// The same PC with an AI tool on it that was installed since.
    public TutorialEnv With(string kind) => kind switch
    {
        "claude" => this with { Claude = true },
        "chatgpt" => this with { Codex = true },
        _ => this with { Omp = true },
    };

    /// Chat providers found, in Bloom's order: "claude", "chatgpt", "omp".
    public IReadOnlyList<string> Providers =>
        [.. new[] { (Claude, "claude"), (Codex, "chatgpt"), (Omp, "omp") }.Where(p => p.Item1).Select(p => p.Item2)];
    public bool AnyProvider => Claude || Codex || Omp;
    public bool Notifier => Claude || Codex || T3;
    /// The lab runs on a chat provider's subscription: with none found its page has nothing to offer.
    public TutorialSteps.Has Has => new(AddonsOffered, Notifier, LabOn && AnyProvider);

    /// QA: stands in for Detect.
    internal static TutorialEnv? Forced;
    public static TutorialEnv Now => Forced ?? Detect();

    public static TutorialEnv Detect()
    {
        var s = Settings.Current;
        return new()
        {
            Claude = Ai.ClaudeSession.FindCli(s.ClaudePath) is not null,
            Codex = Ai.CodexSession.FindCli(s.CodexPath) is not null,
            Omp = Ai.OmpCli.FindCli(s.OmpPath) is not null,
            T3 = Ai.T3Agent.Installed(),
            Everything = Search.EverythingClient.ExePath() is not null || (s.EmbeddedEverything && System.IO.File.Exists(WinKey.EverythingSetup.Shipped(Paths.AppDir))), // the user's, or the embedded one
            AdminOffered = ElevatedWinKey.Offered,
            AddonsOffered = Addons.AddonHub.Offered,
            LabOn = s.LabOn,
        };
    }
}
