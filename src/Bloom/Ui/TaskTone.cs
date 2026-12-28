using System.Windows.Media;

namespace Bloom.Ui;

/// A task's words across the board, chat, home and notices. The board takes the colours into its snapshot
/// before painting a cover on another thread, so reading a word alone must not touch a brush.
internal static class TaskTone
{
    public static string Running => Tr("진행 중", "In progress");
    public static string Approval => Tr("승인 대기", "Awaiting approval");
    public static string Reply => Tr("답변 대기", "Needs reply");
    public static string Done => Tr("완료", "Done");
    public static string Failed => Tr("실패", "Failed");

    public static SolidColorBrush RunningInk => Theme.P.TextFaint;
    public static SolidColorBrush WaitingInk => Theme.P.Warn;
    public static SolidColorBrush DoneInk => Theme.P.Ok;
}
