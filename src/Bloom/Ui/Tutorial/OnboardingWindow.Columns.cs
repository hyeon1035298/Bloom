using System.Windows.Controls;
using Bloom.Core;

namespace Bloom.Ui;

/// 홈 나누기: the home's columns in three pictures, picked as 홈 편집's picker picks them (Launcher.SetHomeColumns: kept,
/// and the launcher widened when it is too narrow for them). Until one is pressed nothing is kept and the home stays as
/// it was (two columns from HomeColumns.TwoColumnWidth), so the lit picture is the count the launcher shows now.
internal sealed partial class OnboardingWindow
{
    private void HomeColumnsPick(StackPanel page)
    {
        page.Children.Add(TutorialParts.Header(Tr("홈 나누기", "Home Columns"),
            Tr("홈의 블록을 몇 열로 놓을지 고릅니다.", "Choose how many columns the home's blocks use.")));
        int now = Home.Picked() is var picked && picked > 0 ? picked : HomeColumns.Fit(Settings.Current.Width, 0);
        var choices = new (TutorialScene picture, string name, string about)[]
        {
            (TutorialScene.ColumnsOne, Tr("1열", "1 column"), Tr("블록을 위아래로", "Blocks stacked")),
            (TutorialScene.ColumnsTwo, Tr("2열", "2 columns"), Tr("블록을 나란히", "Blocks side by side")),
            (TutorialScene.ColumnsThree, Tr("3열", "3 columns"), Tr("런처가 넓어짐", "Widens the launcher")),
        };
        var grid = Under(new TileGrid(choices.Length, 9, 9), 18);
        for (int i = 0; i < choices.Length; i++)
        {
            var (picture, name, about) = choices[i];
            grid.Add(new PictureTile(TutorialArt.For(picture, TutorialArt.ColumnsWidth, TutorialArt.ColumnsHeight), TutorialArt.ColumnsHeight,
                name, about, TileMark.Pick, i + 1 == now));
        }
        grid.PickOne(i => Launcher.SetHomeColumns(i + 1));
        page.Children.Add(grid);
        page.Children.Add(Under(TutorialParts.Note(Tr("홈 편집에서 언제든 바꿀 수 있습니다.", "You can change this any time in Edit Home.")), 14));
    }
}
