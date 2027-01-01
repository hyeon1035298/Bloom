using System.Windows.Controls;
using Bloom.Core;
using Bloom.Lab;

namespace Bloom.Ui;

/// The 디자인 실험실 page: its four experiments in a row of pictures, the three places it opens from in a row of smaller
/// ones, and its blocks for the home. It sets nothing; an update brings it back once for a user who had the tour before
/// it (TutorialSteps.Late).
internal sealed partial class OnboardingWindow
{
    /// The pictures' heights; an update's run has the tag over the title, so they give it the room.
    private const double LabScene = 84, LabSceneLow = 72, LabWhereScene = 66, LabWhereSceneLow = 60;

    private void Lab(StackPanel page)
    {
        page.Children.Add(TutorialParts.Header(Tr("디자인 실험실", "Design Lab"),
            Tr("AI 구독으로 디자인 도구 네 가지를 쓸 수 있습니다.", "Use four design tools with your AI subscription."), NewTag));
        double scene = UpdateOnly ? LabSceneLow : LabScene, whereScene = UpdateOnly ? LabWhereSceneLow : LabWhereScene;

        var kinds = Under(new TileGrid(4, 8, 8), 18);
        void Kind(LabKind kind, TutorialScene picture, string about) =>
            kinds.Add(new PictureTile(TutorialArt.For(picture, 132, scene), scene, LabKindText.Name(kind), about));
        // the tour's short lines, one line each in Korean (the lab's own are longer than a quarter of the page has room for)
        Kind(LabKind.ImagePrompt, TutorialScene.LabImagePrompt, Tr("레이어 프롬프트 만듦", "Turns an image into layer prompts"));
        Kind(LabKind.TypeQa, TutorialScene.LabTypeQa, Tr("글자 간격과 크기를 잼", "Measures spacing and size"));
        Kind(LabKind.Taste, TutorialScene.LabTaste, Tr("색, 글꼴, 규칙을 뽑음", "Pulls colors, fonts, and rules"));
        Kind(LabKind.Frames, TutorialScene.LabFrames, Tr("기기 화면에 넣음", "Puts a screenshot in a device frame"));
        page.Children.Add(kinds);

        page.Children.Add(Under(TutorialParts.Label(Tr("여는 곳", "Where to open")), 16));
        var where = new TileGrid(3, 9, 9);
        void Where(TutorialScene picture, string name, string about) =>
            where.Add(new PictureTile(TutorialArt.For(picture, 178, whereScene), whereScene, name, about, small: true));
        Where(TutorialScene.LabChat, Tr("AI 채팅", "AI chat"), Tr("왼쪽의 ‘디자인 실험실’", "‘Design Lab’ at the left"));
        Where(TutorialScene.LabLauncher, Tr("런처", "Launcher"), Tr("‘디자인 실험실’ 검색", "Search ‘Design Lab’"));
        Where(TutorialScene.LabLens, "Bloom Lens", Tr("‘실험실로 보내기’", "‘Send to Design Lab’"));
        page.Children.Add(where);

        page.Children.Add(Under(TutorialParts.Note(Tr("홈 편집의 ‘블록 넣기’에서 실험실 블록을 홈에 둘 수 있습니다.",
            "Use ‘Add blocks’ in Edit Home to put Lab blocks on the home.")), 14));
    }
}
