using System.Windows;
using System.Windows.Controls;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// 설정 › 작업 알림 while it is off: under the switch a picture of what it brings (NoticeStage), and in four notes what one
/// can do with it. Its settings come in their place with the switch.
internal sealed partial class SettingsView
{
    /// Between two notes, and the least width one needs before they stand in fewer columns.
    private const double NoteGap = 22, NoteLeast = 180;

    private void NoticesOff()
    {
        var stage = NoticeStage.Make();
        stage.Margin = new Thickness(Side, CardGap, Side, 0);
        stack.Children.Add(stage);
        stack.Children.Add(new CardRows(NoteLeast, NoteGap)
        {
            Margin = new Thickness(Side, NoteGap, Side, 0),
            Children =
            {
                NoticeNote(G.Done, Tr("작업 완료", "Completed"), Tr("누르면 작업하던 창으로 갑니다", "Click to go to its window")),
                NoticeNote(G.Clock, Tr("승인과 질문", "Approvals and questions"), Tr("카드에서 바로 답합니다", "Answer right on the card")),
                NoticeNote(G.Warning, Tr("한도 임박", "Limit almost reached"), Tr("20% 남으면 알립니다", "Shown when 20% is left")),
                NoticeNote(G.Gears, Tr("자리와 소리", "Position and sound"), Tr("켜면 아래에서 고릅니다", "Choose them below once it is on")),
            },
        });
    }

    private static StackPanel NoticeNote(char glyph, string title, string text)
    {
        var mark = Theme.Glyph(glyph, 14, Theme.P.Text);
        mark.Margin = new Thickness(0, 0, 8, 0);
        var line = Theme.T(Hangul.KeepAll(text), AboutSize, Theme.P.TextFaint, ellipsis: false);
        line.TextWrapping = TextWrapping.Wrap;
        line.Margin = new Thickness(0, 4, 0, 0);
        return new StackPanel
        {
            Children =
            {
                new StackPanel { Orientation = Orientation.Horizontal, Children = { mark, Theme.T(title, TitleSize, Theme.P.Text, ellipsis: false) } },
                line,
            },
        };
    }
}
