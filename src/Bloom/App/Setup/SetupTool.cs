using System;
using System.Runtime.InteropServices;

namespace Bloom.App;

/// One row. Source is shown with Name before offering Install. Path and Version describe the file actually
/// found; Progress is a fraction of Step, or null when the server did not announce a length.
internal sealed record SetupTool(string Kind)
{
    public SetupState State { get; init; } = SetupState.Looking;
    public string? Path { get; init; }
    public string? Version { get; init; }
    public string? AccountId { get; init; }
    public string? LogPath { get; init; }
    public double? Progress { get; init; }
    public string Step { get; init; } = "";
    public string? Error { get; init; }
    public bool Busy => State is SetupState.Looking or SetupState.Installing or SetupState.SigningIn || Step.Length > 0;

    public string Name => Kind switch
    {
        "claude" => "Claude Code",
        "chatgpt" => "ChatGPT (Codex CLI)",
        "omp" => "omp",
        _ => throw new ArgumentOutOfRangeException(nameof(Kind)),
    };

    public string Source => Kind switch
    {
        "claude" => "downloads.claude.ai",
        "chatgpt" => "releases.openai.com / github.com/openai/codex",
        "omp" => "github.com/can1357/oh-my-pi",
        _ => throw new ArgumentOutOfRangeException(nameof(Kind)),
    };

    // The first screen stays offline. These are typical transfer sizes from the published Windows releases,
    // never the size limit or a progress denominator. A download uses its own verified metadata and headers.
    public long EstimatedDownloadBytes => Kind switch
    {
        "claude" => Arm ? 348_887_200 : 328_540_832,
        "chatgpt" => Arm ? 193_367_123 : 209_374_184,
        "omp" => Arm ? 372_146_944 : 388_811_008,
        _ => throw new ArgumentOutOfRangeException(nameof(Kind)),
    };

    private static bool Arm => RuntimeInformation.OSArchitecture == Architecture.Arm64;

    public string Guide => Kind switch
    {
        "claude" => "https://code.claude.com/docs/en/setup",
        "chatgpt" => "https://developers.openai.com/codex/cli/",
        "omp" => "https://github.com/can1357/oh-my-pi#install",
        _ => throw new ArgumentOutOfRangeException(nameof(Kind)),
    };

    public bool RequiresAdmin => false;
    public string InstallNotice => Tr("현재 사용자만 Bloom에서 쓸 수 있게 설치합니다. 관리자 권한은 필요 없습니다.", "Only this user can use the tool in Bloom. No administrator access needed.");

    public string Message => Step.Length > 0 ? Step : State switch
    {
        SetupState.Looking => Tr("설치 확인 중", "Looking for the tool"),
        SetupState.Missing => Tr("설치 안 됨", "Not installed"),
        SetupState.Installing => Tr("설치 중", "Installing"),
        SetupState.Installed => Tr("설치됨", "Installed"),
        SetupState.NeedsSignIn when Kind == "omp" => Tr("omp에서 사용할 계정에 로그인하세요.", "Sign in to a provider in omp."),
        SetupState.NeedsSignIn when AccountId == Kind => Tr("로그인하면 Bloom에 계정이 추가됩니다. AI 채팅 계정은 바뀌지 않습니다.", "Signing in adds an account to Bloom. The AI chat account stays the same."),
        SetupState.NeedsSignIn => Tr("새 창에서 로그인하세요. AI 채팅 계정은 바뀌지 않습니다.", "Use the separate window to sign in. The AI chat account stays the same."),
        SetupState.SigningIn => Tr("열린 창에서 로그인을 마치세요.", "Use the open window to finish signing in."),
        SetupState.Ready => Tr("사용 가능", "Ready"),
        SetupState.Failed => Error ?? SetupError.Check,
        _ => Tr("취소됨", "Cancelled"),
    };

    public string ActionText => State == SetupState.SigningIn && Step.Length == 0 && Kind != "omp"
        ? Tr("대기 중지", "Stop waiting") : Busy ? Tr("취소", "Cancel") : State switch
        {
            SetupState.Missing => Tr("설치", "Install"),
            SetupState.NeedsSignIn => Tr("로그인", "Sign in"),
            SetupState.Cancelled or SetupState.Failed => Tr("다시 시도", "Retry"),
            _ => Tr("다시 확인", "Check again"),
        };

    public string LogText => Tr("설치 기록 열기", "Open setup log");
    public string GuideText => Tr("공식 설치 안내", "Official installation guide");
}
