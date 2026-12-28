using System.Linq;

namespace Bloom.App;

/// Rows for stills of the three setup entry points. No files, account, process or network access.
internal static class SetupSamples
{
    public static AiSetup Make(SetupState state) => Make(state, state, state);

    public static AiSetup Make(SetupState claude, SetupState chatgpt, SetupState omp) =>
        new(new[] { ("claude", claude, "2.1.12"), ("chatgpt", chatgpt, "0.123.0"), ("omp", omp, "19.1.0") }
            .Select(sample => Row(sample.Item1, sample.Item2, sample.Item3)).ToArray());

    private static SetupTool Row(string kind, SetupState state, string version)
    {
        bool found = state is SetupState.Installed or SetupState.NeedsSignIn or SetupState.SigningIn or SetupState.Ready;
        return new(kind)
        {
            State = state,
            AccountId = found && kind != "omp" ? kind : null,
            Version = found ? version : null,
            Path = found ? SetupPaths.Executable(@"C:\Tools", kind) : null,
            Step = state == SetupState.Installing ? Tr("다운로드 중", "Downloading") : "",
            Progress = state == SetupState.Installing ? 0.53 : null,
            Error = state == SetupState.Failed ? SetupError.Integrity : null,
        };
    }
}
