using Bloom.Core;
using Bloom.Lab;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

internal sealed partial class Engine
{
    private Section PictureBlock(HomeWidget w)
    {
        var block = new Section(Home.Name(w.Key))
        {
            Head = HomeHead.None,
            WidgetKey = w.PicturePath,
            Size = wide => PicturePlate.Sizes(wide, w.PictureAspect),
        };
        block.Lay = at => HomeBody.Filling(PicturePlate.Of(at, w.PicturePath, () => ChoosePicture(block)));
        return block;
    }

    private void ChoosePicture(Section block)
    {
        host.Window.Dismiss(keepEdit: true);
        string? path;
        try
        {
            path = LabFileDialog.Open(null, Tr("그림 고르기", "Choose a picture"), PictureFiles.Filter);
        }
        finally
        {
            host.Summon();
        }
        if (string.IsNullOrEmpty(path)) return;
        var (wide, high) = PicturePlate.Accepts(path) ? PictureFiles.Size(path) : (0, 0);
        if (wide <= 0 || high <= 0)
        {
            host.Window.ShowToast(Tr("그림을 찾을 수 없습니다", "The picture cannot be found"));
            return;
        }
        ChangeBlock(block, saved =>
        {
            saved.PicturePath = path;
            saved.PictureAspect = (double)wide / high;
        });
    }
}
