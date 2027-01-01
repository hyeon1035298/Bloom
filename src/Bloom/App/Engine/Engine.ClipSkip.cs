using Bloom.Clip;
using Bloom.Search;

namespace Bloom.App;

/// Clipboard history › 더보기: the app a copy came from is kept out of the history from now on.
internal sealed partial class Engine
{
    /// null when the app is not known, is Bloom itself, or is out already (a pinned entry of it stays).
    private ActionItem? ClipSkip(ClipEntry e) => e.Source is { Length: > 0 } app && app != "Bloom" && !ClipboardHistory.Skips(app)
        ? new() { Title = Tr("이 앱은 기록하지 않기", "Stop keeping copies from this app"), Glyph = G.Hide, Group = ActionGroup.Bloom, StayOpen = true, Run = () => AskClipSkip(app) }
        : null;

    /// Its entries go too, so it asks first.
    private void AskClipSkip(string app)
    {
        int many = host.Clipboard.Unpinned(app);
        var (title, body, step) = ClipSkipQuestion(app, many);
        host.Window.Confirm(title, body,
            new ActionItem
            {
                Title = step,
                Glyph = G.Hide,
                Danger = many > 0,
                StayOpen = true,
                Run = () =>
                {
                    host.Clipboard.Skip(app);
                    host.Window.Refresh(false);
                    host.Window.ShowToast(Tr($"이제 ‘{app}’에서 복사한 내용을 기록하지 않습니다", $"Copies from ‘{app}’ are no longer kept"));
                },
            });
    }

    internal static (string title, string body, string step) ClipSkipQuestion(string app, int many)
    {
        string back = Tr("다시 기록하려면 설정 › 도구에서 바꿀 수 있습니다.", "To keep them again, go to Settings › Tools.");
        return (Tr($"‘{app}’에서 복사한 내용을 기록하지 않습니다", $"Stop keeping copies from ‘{app}’?"),
            many > 0 ? Tr($"고정하지 않은 항목 {many}개도 지웁니다.", $"Its unpinned items ({many}) are deleted too.") + "\n" + back : back,
            Tr("기록하지 않기", "Stop keeping"));
    }
}
