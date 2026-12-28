namespace Bloom.Ui;

/// The default style's colours. Dark: the window is the deepest and what lies on it comes up in steps: a card, a tile, the
/// plane under what is chosen, a tile on that plane. Light: the cards are paler than the window, like paper, and what lies
/// on them is deeper again. A card is solid until the user asks for more to come through (GlassSee.Card); what lies on a
/// card in one place and on the bare window in another is a thin layer, a step up from either. Words keep 4.5:1 on every
/// one they are drawn on, faint ones turning dim on the chosen plane (SelectedTone).
internal sealed partial class Palette
{
    private void Default(bool dark)
    {
        (cardAlpha, paneIsCard, litInAccent) = (0xFF, true, false);
        if (dark)
        {
            Set(Solid, 0xFF141518);
            Set(Text, 0xFFECEDEE);
            Set(TextDim, 0xFFCBCCD6);
            Set(TextFaint, 0xFFA6A8B6);
            Set(TextOnFrame, 0xFFA6A8B6);
            Set(Line, 0x17FAFAFA);
            Set(Rule, 0x17FAFAFA);
            Set(Edge, 0x26FAFAFA);
            Set(EdgeStrong, 0x40FAFAFA);
            Set(Card, 0xFF1F2025);
            Set(CardLine, 0x00FAFAFA);
            Set(Raised, 0xFF2C2E35);
            Set(Lifted, 0xFF2C2E35);
            Set(PaneOver, 0x0FFAFAFA);
            Set(PaneOn, 0xFF34363E);
            Set(Lead, 0xFF2C2E35);
            Set(LeadLine, 0x00FAFAFA);
            Set(Hover, 0x0FFAFAFA);
            Set(Selected, 0xFF34363E);
            Set(Tile, 0x0FD6E8FE); // #2A2C32 on a card
            Set(TileFg, 0xFFCBCCD6);
            Set(TileOff, 0xFFA6A8B6);
            Set(TileOn, 0xFF454852);
            Set(TileOnHover, 0xFF50535E);
            Set(On, 0xFF50535E);
            Set(OnFg, 0xFFECEDEE);
            Set(Key, 0xFF2A2C32);
            Set(KeyFg, 0xFFCBCCD6);
            Set(TileKey, 0x12D6E8FE);
            Set(Btn, 0xFF2A2C32);
            Set(BtnHover, 0xFF363840);
            Set(Chip, 0xFF2A2C32);
            Set(SegWell, 0x4204050A);
            Set(SegOn, 0xFF34363E);
            Set(SegWellOn, 0x4204050A);
            Set(Track, 0x26FAFAFA);
            Set(Off, 0x2BFAFAFA);
            Set(Thumb, 0x26ECEDEE);
            Set(Bar, 0x26FAFAFA);
            Set(BarDay, 0x4DFAFAFA);
            Set(Well, 0x4204050A);
            Set(Code, 0x5C060609);
            Set(CodeWell, 0xFF101114);
            Set(Popup, 0xFF24262B);
            Set(LeadPane, 0xFF2C2E35);
            Set(PopupLine, 0x14FAFAFA);
            Set(Dock, 0xFF1F2025);
            Set(DockLine, 0x17FAFAFA);
            Set(DockDot, 0xFFF4BD62);
            Set(Ok, 0xFF4FC47F);
            Set(Warn, 0xFFF4BD62);
            Set(Danger, 0xFFE77578);
            Set(DangerFill, 0xFFC62F35);
            Set(Claude, 0xFFE8916B);
            Set(ChatGpt, 0xFF63C0A0);
            Set(Gemini, 0xFF8CB0FB);
            Set(Menu, 0xFF24262B);
            Set(MenuOuter, 0x5C03040C);
            Set(Knob, 0xFFECEDEE);
            Set(KnobShade, 0x8003040C);
            return;
        }
        Set(Solid, 0xFFEBEBEE);
        Set(Text, 0xFF1D1F27);
        Set(TextDim, 0xFF434753);
        Set(TextFaint, 0xFF5E6270);
        Set(TextOnFrame, 0xFF5E6270);
        Set(Line, 0x1A181C30);
        Set(Rule, 0x1A181C30);
        Set(Edge, 0x26181C30);
        Set(EdgeStrong, 0x40181C30);
        Set(Card, 0xFFFAFAFB);
        Set(CardLine, 0x00181C30);
        Set(Raised, 0xFFEDEDF0);
        Set(Lifted, 0xFFEDEDF0);
        Set(PaneOver, 0x0D181C30);
        Set(PaneOn, 0x1A181C30);
        Set(Lead, 0x00FAFAFB);
        Set(LeadLine, 0x1A181C30);
        Set(Hover, 0x0D181C30);
        Set(Selected, 0x1A181C30); // #E3E3E6 on a card
        Set(Tile, 0x11181C30); // #EBEBED on a card
        Set(TileFg, 0xFF434753);
        Set(TileOff, 0xFF5F6371);
        Set(TileOn, 0xFFC8C9D2);
        Set(TileOnHover, 0xFFBABBC6);
        Set(On, 0xFFC8C9D2);
        Set(OnFg, 0xFF1D1F27);
        Set(Key, 0x11181C30);
        Set(KeyFg, 0xFF434753);
        Set(TileKey, 0x11181C30);
        Set(Btn, 0x11181C30);
        Set(BtnHover, 0x1D181C30);
        Set(Chip, 0x11181C30);
        Set(SegWell, 0x0D181C30);
        Set(SegOn, 0x1A181C30);
        Set(SegWellOn, 0x73FAFAFA);
        Set(Track, 0x29181C30);
        Set(Off, 0x33181C30);
        Set(Thumb, 0x261D1F27);
        Set(Bar, 0x29181C30);
        Set(BarDay, 0x57181C30);
        Set(Well, 0x0D181C30);
        Set(Code, 0x14181C30);
        Set(CodeWell, 0xFFE0E1E6);
        Set(Popup, 0xFFFAFAFB);
        LeadPane.Color = Card.Color;
        Set(PopupLine, 0x14181C30);
        Set(Dock, 0xFFFAFAFB);
        Set(DockLine, 0x1A181C30);
        Set(DockDot, 0xFFBD7605);
        Set(Ok, 0xFF0E793C);
        Set(Warn, 0xFF8D5300);
        Set(Danger, 0xFFB3363A);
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
