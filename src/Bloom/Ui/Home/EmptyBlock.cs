using System.Windows;
using Bloom.Core;

namespace Bloom.Ui;

/// What a block of the home says in place of what it has nothing to show of: small faint words on as many lines as they need,
/// the first of them where a block's first line is.
internal static class EmptyBlock
{
    /// The rows of the block that hold them in the narrowest place too.
    public const int Rows = 2;

    private const double Line = 18, Top = 9;

    public static HomeBody In(string words, HomeSpot at)
    {
        var said = Theme.T(Hangul.KeepAll(words), Row.HomeRest, Theme.P.TextFaint, ellipsis: false);
        (said.TextWrapping, said.LineHeight, said.LineStackingStrategy, said.VerticalAlignment) = (TextWrapping.Wrap, Line, LineStackingStrategy.BlockLineHeight, VerticalAlignment.Top);
        var on = new Placed(at.Inner, at.Body);
        on.Put(said, 0, Top, at.Inner, at.Body - Top);
        return HomeBody.Of(on);
    }
}
