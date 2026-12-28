namespace Bloom.Ui;

internal sealed partial class Palette
{
    /// The ink of what lies on a song's cover, and that on a plate of that ink.
    private const uint CoverInk = 0xFFECEDEE, CoverDim = 0xFFC9CCD6, CoverGround = 0xFF1B1D24;

    /// Over a song's cover, blurred under a dark glass (PlayerGround): one ink and thin plates of it, the same in both
    /// themes, since the cover and not the theme gives the ground its colour. What is on and how full something is have the
    /// ink's colour too: the accent cannot be read on every cover. Windows' contrast colours go before all of that.
    public void OverCover()
    {
        Apply(true, null);
        if (Theme.P.ContrastTheme)
        {
            SystemContrast();
            return;
        }
        Set(Solid, CoverGround);
        foreach (var words in new[] { Text, Accent, Mark, Main, AccentText, OnFg }) Set(words, CoverInk);
        foreach (var words in new[] { TextDim, TextFaint, TextOnFrame, TileFg, TileOff, KeyFg }) Set(words, CoverDim);
        foreach (var words in new[] { MainInk, MarkInk, AccentInk }) Set(words, CoverGround);
        foreach (var plate in new[] { Tile, Btn, Chip, Key, Well, Selected, SegOn, Raised }) Set(plate, 0x1CECEEF4);
        foreach (var plate in new[] { BtnHover, TileOn, TileOnHover, On }) Set(plate, 0x2EECEEF4);
        Set(Hover, 0x14ECEEF4);
        Set(Selection, 0x4DECEEF4);
        foreach (var rest in new[] { Track, Thumb }) Set(rest, 0x3DECEEF4);
        Set(CardLine, 0x24ECEEF4);
        Set(MainOver, 0xFFDCDEE4);
        mainDown = C(CoverDim);
    }
}
