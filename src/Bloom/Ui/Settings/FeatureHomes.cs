using System.Collections.Generic;

namespace Bloom.Ui;

/// Where a feature of 설정 › 기능 (Features.All) has lines of its own: the page they are on. The one list for both ends:
/// the 기능 page's line of such a feature opens there (›), and there its lines start with the same switch, dimmed while
/// it is off (SettingsView.FeatureGate, which takes only the features named here).
internal static class FeatureHomes
{
    public static readonly IReadOnlyDictionary<string, string> Page = new Dictionary<string, string>
    {
        ["chat"] = "ai", // AI 채팅 › 기본
        ["quick"] = "ai", // AI 채팅 › 번역 · AI 빠른 동작
        ["windows"] = "launcher", // 런처 › 검색 결과 › 열린 창도 함께 찾기
        ["bookmarks"] = "launcher", // 런처 › 웹 검색
        ["quicklinks"] = "launcher",
        ["lens"] = "tools", // 도구 › Bloom Lens
        ["timers"] = "tools",
        ["color"] = "tools",
        ["player"] = "tools",
    };
}
