namespace Bloom.Ui;

/// The colours of 글래스. A card is dark or pale as the theme is, nearly solid until the user asks for more to come through
/// (GlassSee.Card); everything on a card is a thin layer of the other tone, each step a little more of it. What is lit has
/// the accent's colour. Words keep 4.5:1 on the bare glass too, which the frost and the tint hold in its range (StyleForm).
/// What hides something else (a menu, what is carried) is solid.
internal sealed partial class Palette
{
    private void Glass(bool dark)
    {
        (paneIsCard, litInAccent) = (false, true);
        if (dark)
        {
            cardAlpha = 0xDC;
            Set(Solid, 0xFF222224);
            Set(Text, 0xFFF4F4F5);
            Set(TextDim, 0xFFC8C8CA);
            Set(TextFaint, 0xFFB3B3B5);
            Set(TextOnFrame, 0xFFC8C8CA);
            Set(Line, 0x17FAFAFA);
            Set(Rule, 0x17FAFAFA);
            Set(Edge, 0x26FAFAFA);
            Set(EdgeStrong, 0x40FAFAFA);
            Set(Card, 0xFF1B1B1E);
            Set(CardLine, 0x13FFFFFF);
            Set(Raised, 0x12FAFAFA);
            Set(Lifted, 0xFF2B2D34);
            Set(Pane, 0x12FAFAFA);
            Set(PaneOver, 0x1AFAFAFA);
            Set(PaneOn, 0x22FAFAFA);
            Set(Lead, 0xE02F3139);
            Set(LeadLine, 0x00FAFAFA);
            Set(Hover, 0x0FFAFAFA);
            Set(Selected, 0x1CFAFAFA);
            Set(Tile, 0x16FAFAFA);
            Set(TileFg, 0xFFC8C8CA);
            Set(TileOff, 0xFFC8C8CA);
            Set(TileOn, 0x24FAFAFA);
            Set(TileOnHover, 0x30FAFAFA);
            Set(Key, 0x1AFAFAFA);
            Set(KeyFg, 0xFFC8C8CA);
            Set(TileKey, 0x1AFAFAFA);
            Set(Btn, 0x1AFAFAFA);
            Set(BtnHover, 0x29FAFAFA);
            Set(Chip, 0x1AFAFAFA);
            Set(SegWell, 0x0FFAFAFA);
            Set(SegOn, 0x24FAFAFA);
            Set(SegWellOn, 0x12FAFAFA);
            Set(Track, 0x29FAFAFA);
            Set(Off, 0x30FAFAFA);
            Set(Thumb, 0x29ECEDEE);
            Set(Bar, 0x29FAFAFA);
            Set(BarDay, 0x4DFAFAFA);
            Set(Well, 0x12FAFAFA);
            Set(Code, 0x17FAFAFA);
            Set(CodeWell, 0xFF121317);
            Set(Popup, 0xFF222225);
            Set(LeadPane, 0xE02F3139);
            Set(PopupLine, 0x1FFAFAFA);
            Set(Dock, 0xFF202127);
            Set(DockLine, 0x1FFAFAFA);
            Set(DockDot, 0xFFF4BD62);
            Set(Ok, 0xFF58C98F);
            Set(Warn, 0xFFF4BD62);
            Set(Danger, 0xFFEB8184);
            Set(DangerFill, 0xFFC62F35);
            Set(Claude, 0xFFE8916B);
            Set(ChatGpt, 0xFF63C0A0);
            Set(Gemini, 0xFF8CB0FB);
            Set(Menu, 0xFF222225);
            Set(MenuOuter, 0x5C03040C);
            Set(Knob, 0xFFEAEAEA);
            Set(KnobShade, 0x8003040C);
            return;
        }
        cardAlpha = 0xE2;
        Set(Solid, 0xFFE4E5EA);
        Set(Text, 0xFF1F1F1F);
        Set(TextDim, 0xFF3F4350);
        Set(TextFaint, 0xFF555968);
        Set(TextOnFrame, 0xFF3F4350);
        Set(Line, 0x1A181C30);
        Set(Rule, 0x1A181C30);
        Set(Edge, 0x26181C30);
        Set(EdgeStrong, 0x40181C30);
        Set(Card, 0xFFFAFAFB);
        Set(CardLine, 0x14000000);
        Set(Raised, 0x0B181C30);
        Set(Lifted, 0xFFF4F4F7);
        Set(Pane, 0x0B181C30);
        Set(PaneOver, 0x12181C30);
        Set(PaneOn, 0x1A181C30);
        Set(Lead, 0x00FAFAFB);
        Set(LeadLine, 0x1A181C30);
        Set(Hover, 0x0D181C30);
        Set(Selected, 0x13181C30);
        Set(Tile, 0x10181C30);
        Set(TileFg, 0xFF4A4E5B);
        Set(TileOff, 0xFF4A4E5B);
        Set(TileOn, 0x1C181C30);
        Set(TileOnHover, 0x29181C30);
        Set(Key, 0x11181C30);
        Set(KeyFg, 0xFF3F4350);
        Set(TileKey, 0x11181C30);
        Set(Btn, 0x11181C30);
        Set(BtnHover, 0x1D181C30);
        Set(Chip, 0x11181C30);
        Set(SegWell, 0x0D181C30);
        Set(SegOn, 0x1A181C30);
        Set(SegWellOn, 0x73FAFAFA);
        Set(Track, 0x29181C30);
        Set(Off, 0x33181C30);
        Set(Thumb, 0x291D1F27);
        Set(Bar, 0x29181C30);
        Set(BarDay, 0x57181C30);
        Set(Well, 0x0D181C30);
        Set(Code, 0x14181C30);
        Set(CodeWell, 0xFFE6E7EC);
        Set(Popup, 0xFFFAFAFB);
        LeadPane.Color = Pane.Color;
        Set(PopupLine, 0x14181C30);
        Set(Dock, 0xFFFAFAFB);
        Set(DockLine, 0x1A181C30);
        Set(DockDot, 0xFFBD7605);
        Set(Ok, 0xFF146E44);
        Set(Warn, 0xFF8D5300);
        Set(Danger, 0xFFAE3438);
        Set(DangerFill, 0xFFD23A3E); // 4.5:1 under DangerInk
        Set(Claude, 0xFFB9552F);
        Set(ChatGpt, 0xFF157357);
        Set(Gemini, 0xFF2F61CF);
        Set(Menu, 0xFFFAFAFB);
        Set(MenuOuter, 0x1F181C30);
        Set(Knob, 0xFFFAFAFA);
        Set(KnobShade, 0x59181C30);
    }
}
