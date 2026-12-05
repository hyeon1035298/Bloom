using System.Windows.Media;

namespace Bloom.Ui;

/// One soft shadow under a 이슬 glass piece, in dip at 100 %: a colour at an opacity, moved down by `OffsetY`, blurred
/// by `Blur` (the frames' CSS box-shadow blur; DewChrome turns it into composition's blur radius). An opacity of 0 is
/// no shadow (a slot the piece's kind leaves empty).
internal readonly record struct DewShadow(Color Color, float Opacity, float OffsetY, float Blur);
