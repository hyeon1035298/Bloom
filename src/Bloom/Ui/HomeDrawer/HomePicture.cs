using System.Windows.Media;

namespace Bloom.Ui;

/// What a tile of 홈 편집's drawer shows (DrawerTile): a block, or a whole home, as it really looks, in a bitmap as large as
/// the tile needs it. `Sample`: some of it is made up (HomeSamples).
internal sealed record HomePicture(ImageSource Image, bool Sample);
