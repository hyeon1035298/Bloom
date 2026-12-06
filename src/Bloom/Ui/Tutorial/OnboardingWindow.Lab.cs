using System;
using System.Windows.Controls;
using Bloom.Core;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// The 디자인 실험실 page: its four experiments, where it opens, and its blocks for the home. It sets nothing; an update
/// brings it back once for a user who had the tour before it (TutorialSteps.Late).
internal sealed partial class OnboardingWindow
{
    private const double LabScene = 44, LabSceneLow = 30, LabWhereScene = 36;

    private void Lab(StackPanel page)
    {
        page.Children.Add(TutorialParts.Header(Tr("디자인 실험실", "Design Lab"),
            Tr("AI 구독으로 디자인 실험 네 가지를 돌립니다.", "Runs four design experiments on your AI subscription."), NewTag));
        var kinds = Under(new TileGrid(2, 10, 9), 18);
        double scene = UpdateOnly ? LabSceneLow : LabScene; // the tag over the title takes the room
        foreach (var kind in new[] { LabKind.ImagePrompt, LabKind.TypeQa, LabKind.Taste, LabKind.Frames })
            kinds.Add(new PictureTile(Plain(LabKindText.Glyph(kind), Math.Round(scene * .7)), scene, LabKindText.Name(kind), LabKindText.About(kind)));
        page.Children.Add(kinds);

        page.Children.Add(Under(TutorialParts.Label(Tr("여는 곳", "Where to open")), 14));
        var where = Under(new TileGrid(3, 9, 0), 6);
        void Where(char glyph, string name, string about) => where.Add(new PictureTile(Plain(glyph, 24), LabWhereScene, name, about, small: true));
        Where(G.Sparkle, Tr("AI 채팅", "AI chat"), Tr("‘실험실’ 탭", "‘Lab’ tab"));
        Where(G.Search, Tr("런처", "Launcher"), Tr("‘디자인 실험실’ 검색", "Search ‘Design Lab’"));
        Where(G.Page, "Bloom Lens", Tr("‘실험실로 보내기’", "‘Send to Design Lab’"));
        page.Children.Add(where);

        page.Children.Add(Under(TutorialParts.Note(Tr("홈 편집의 ‘+ 블록 추가’로 실험실 블록을 홈에 둘 수 있습니다.",
            "Put Lab blocks on the home with ‘+ Add Block’ in Edit Home.")), 12));
    }
}
