using System.Linq;
using System.Windows;
using System.Windows.Input;
using Bloom.App;

namespace Bloom.Ui;

/// Choices keep their result order even though the main step is drawn last. Esc and closing
/// take the last result, Enter only a default the caller explicitly named.
internal sealed class ConfirmWindow : SheetWindow
{
    private MessageBoxResult result;

    private ConfirmWindow(Window? owner, string title, string text, (string label, MessageBoxResult value, ButtonTone tone)[] choices, int byDefault,
        FrameworkElement? below = null, double width = 0)
        : base(owner, title, text, width)
    {
        result = choices[^1].value;
        if (below is not null) Body.Children.Add(below);
        var steps = new SmoothBorder[choices.Length];
        bool led = choices.Any(c => c.tone == ButtonTone.Accent); // one main step: what Enter takes beside it has a ring
        for (int i = 0; i < choices.Length; i++)
        {
            var value = choices[i].value;
            var tone = choices[i].tone;
            bool ringed = i == byDefault && (tone == ButtonTone.Danger || led && tone != ButtonTone.Accent);
            if (i == byDefault && !ringed) tone = ButtonTone.Accent;
            var button = ActionButton.Step(choices[i].label, () =>
            {
                result = value;
                Close();
            }, tone);
            if (tone == ButtonTone.Danger) ActionButton.RedWords(button);
            if (ringed) ButtonLook.Ring(button, true);
            steps[i] = button;
        }
        Actions(steps);

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close(); // the last choice stands
                e.Handled = true;
            }
            else if (e.Key == Key.Enter && byDefault >= 0 && !TutorialParts.TakesEnter(Keyboard.FocusedElement))
            {
                result = choices[byDefault].value;
                Close();
                e.Handled = true;
            }
        };
    }

    private static (string, MessageBoxResult, ButtonTone)[] Plain((string label, MessageBoxResult value)[] choices) =>
        choices.Select((c, i) => (c.label, c.value, i == 0 ? ButtonTone.Accent : ButtonTone.Plain)).ToArray();

    /// QA runs (`--qa-set datawipe`): answers in place of the user, given the question's window unshown.
    internal static System.Func<Window, MessageBoxResult>? QaAnswer;

    /// Shows the question and waits; returns the value of the button pressed (the last one on Esc / ✕).
    public static MessageBoxResult Ask(Window? owner, string title, string text, params (string label, MessageBoxResult value)[] choices) =>
        new ConfirmWindow(owner, title, text, Plain(choices), -1).Wait();

    /// As Ask, each button in its own tone; `byDefault` is the value Enter picks: the main step, or ringed where it is
    /// destructive or another is the main one.
    public static MessageBoxResult Ask(Window? owner, string title, string text, MessageBoxResult byDefault, params (string label, MessageBoxResult value, ButtonTone tone)[] choices) =>
        new ConfirmWindow(owner, title, text, choices, System.Array.FindIndex(choices, c => c.value == byDefault)).Wait();

    /// As Ask, with `below` between the text and the buttons, on a surface `width` wide (the frame around it not counted).
    public static MessageBoxResult Ask(Window? owner, string title, string text, FrameworkElement below, double width,
        params (string label, MessageBoxResult value)[] choices) =>
        new ConfirmWindow(owner, title, text, Plain(choices), -1, below, width).Wait();

    internal MessageBoxResult Wait()
    {
        if (QaAnswer is { } qa) return qa(this);
        ShowDialog();
        return result;
    }

    /// The form with content, unshown, for a QA capture.
    internal static Window ForQa(string title, string text, FrameworkElement below, double width, params (string label, MessageBoxResult value)[] choices) =>
        new ConfirmWindow(null, title, text, Plain(choices), -1, below, width);

    /// The second question when uninstalling. Only the explicit deletion choice can remove data.
    internal static ConfirmWindow SavedData(Window? owner) => new(owner, Tr("저장된 데이터", "Saved Data"),
        Tr("데이터를 삭제하면 AI 채팅, 설정, 즐겨찾기, 메모, 클립보드 기록이 영구 삭제되고, 추가한 AI 계정에서 먼저 로그아웃합니다. 유지하면 다시 설치한 뒤 그대로 사용할 수 있습니다.", "Deleting data permanently removes AI chats, settings, favorites, notes, and clipboard history, and signs out of added AI accounts first. Keeping data lets you continue where you left off if you reinstall.")
            + (SetupPaths.AnyInstalled ? "\n\n" + Tr("데이터를 삭제하면 Bloom에서 설치한 AI 도구도 함께 삭제됩니다.", "Deleting data also removes AI tools installed from Bloom.") : ""),
        [(Tr("데이터 유지", "Keep Data"), MessageBoxResult.No, ButtonTone.Accent),
         (Tr("데이터 삭제", "Delete Data"), MessageBoxResult.Yes, ButtonTone.Danger),
         (Tr("취소", "Cancel"), MessageBoxResult.Cancel, ButtonTone.Plain)], -1);

    /// A result to read and close (확인).
    public static void Tell(Window? owner, string title, string text) => Ask(owner, title, text, (Tr("확인", "OK"), MessageBoxResult.OK));
}
