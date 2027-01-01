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
            Set(Solid, 0xFF141416);
            Set(Text, 0xFFEAEAEA);
            Set(TextDim, 0xFFBCBCBD);
            Set(TextFaint, 0xFFA0A0A3);
            Set(TextOnFrame, 0xFFA0A0A3);
            Set(Line, 0x14FFFFFF);
            Set(Rule, 0x13FFFFFF);
            Set(Edge, 0x22FFFFFF);
            Set(EdgeStrong, 0x38FFFFFF);
            Set(Card, 0xFF1B1B1E);
            Set(CardLine, 0x0EFFFFFF);
            Set(Raised, 0xFF252527);
            Set(Lifted, 0xFF2E2E30);
            Set(PaneOver, 0x0DFFFFFF);
            Set(PaneOn, 0xFF2E2E30);
            Set(Lead, 0xFF252527);
            Set(LeadLine, 0x0CFFFFFF);
            Set(Hover, 0x0CFFFFFF);
            Set(Selected, 0xFF2E2E30);
            Set(Tile, 0x0BFFFFFF);
            Set(TileFg, 0xFFBCBCBD);
            Set(TileOff, 0xFFA4A4A6);
            Set(TileOn, 0xFF39393C);
            Set(TileOnHover, 0xFF404043);
            Set(On, 0xFF3D3D40);
            Set(OnFg, 0xFFEAEAEA);
            Set(Key, 0xFF252527);
            Set(KeyFg, 0xFFBCBCBD);
            Set(TileKey, 0x10FFFFFF);
            Set(Btn, 0xFF252527);
            Set(BtnHover, 0xFF2E2E30);
            Set(Chip, 0xFF252527);
            Set(SegWell, 0x0EFFFFFF);
            Set(SegOn, 0xFF38383A);
            Set(SegWellOn, 0x16000000);
            Set(Track, 0x21FFFFFF);
            Set(Off, 0x31FFFFFF);
            Set(Thumb, 0x2CEAEAEA);
            Set(Bar, 0x26FFFFFF);
            Set(BarDay, 0x40FFFFFF);
            Set(Well, 0x300A0A0C);
            Set(Code, 0x5409090B);
            Set(CodeWell, 0xFF101012);
            Set(Popup, 0xFF1C1C1E);
            Set(LeadPane, 0xFF252527);
            Set(PopupLine, 0x19FFFFFF);
            Set(Dock, 0xFF1B1B1E);
            Set(DockLine, 0x11FFFFFF);
            Set(DockDot, 0xFFF4BD62);
            Set(Ok, 0xFF4FC47F);
            Set(Warn, 0xFFF4BD62);
            Set(Danger, 0xFFE77578);
            Set(DangerFill, 0xFFC62F35);
            Set(Claude, 0xFFE8916B);
            Set(ChatGpt, 0xFF63C0A0);
            Set(Gemini, 0xFF8CB0FB);
            Set(Menu, 0xFF1C1C1E);
            Set(MenuOuter, 0x5C03040C);
            Set(Knob, 0xFFEAEAEA);
            Set(KnobShade, 0x8003040C);
            return;
        }
        Set(Solid, 0xFFF8F8F8);
        Set(Text, 0xFF1F1F1F);
        Set(TextDim, 0xFF595959);
        Set(TextFaint, 0xFF69696B);
        Set(TextOnFrame, 0xFF69696B);
        Set(Line, 0x12000000);
        Set(Rule, 0x11000000);
        Set(Edge, 0x22000000);
        Set(EdgeStrong, 0x37000000);
        Set(Card, 0xFFFFFFFF);
        Set(CardLine, 0x12000000);
        Set(Raised, 0xFFF5F5F5);
        Set(Lifted, 0xFFEFEFEF);
        Set(PaneOver, 0x09000000);
        Set(PaneOn, 0x12000000);
        Set(Lead, 0xFFFFFFFF);
        Set(LeadLine, 0x12000000);
        Set(Hover, 0x0A000000);
        Set(Selected, 0x11000000);
        Set(Tile, 0x09000000);
        Set(TileFg, 0xFF505050);
        Set(TileOff, 0xFF68686A);
        Set(TileOn, 0xFFDDDDDE);
        Set(TileOnHover, 0xFFD4D4D6);
        Set(On, 0xFFD8D8D8);
        Set(OnFg, 0xFF1F1F1F);
        Set(Key, 0x0A000000);
        Set(KeyFg, 0xFF595959);
        Set(TileKey, 0x0E000000);
        Set(Btn, 0x0B000000);
        Set(BtnHover, 0x14000000);
        Set(Chip, 0x0C000000);
        Set(SegWell, 0x0B000000);
        Set(SegOn, 0xFFFFFFFF);
        Set(SegWellOn, 0x11000000);
        Set(Track, 0x23000000);
        Set(Off, 0x33000000);
        Set(Thumb, 0x331F1F1F);
        Set(Bar, 0x24000000);
        Set(BarDay, 0x48000000);
        Set(Well, 0x0B000000);
        Set(Code, 0x10000000);
        Set(CodeWell, 0xFFEDEDED);
        Set(Popup, 0xFFFFFFFF);
        LeadPane.Color = Card.Color;
        Set(PopupLine, 0x14000000);
        Set(Dock, 0xFFFFFFFF);
        Set(DockLine, 0x12000000);
        Set(DockDot, 0xFFBD7605);
        Set(Ok, 0xFF0E793C);
        Set(Warn, 0xFF8D5300);
        Set(Danger, 0xFFB3363A);
        Set(DangerFill, 0xFFD23A3E); // 4.5:1 under DangerInk
        Set(Claude, 0xFFB9552F);
        Set(ChatGpt, 0xFF157357);
        Set(Gemini, 0xFF2F61CF);
        Set(Menu, 0xFFFFFFFF);
        Set(MenuOuter, 0x1F181C30);
        Set(Knob, 0xFFFAFAFA);
        Set(KnobShade, 0x59181C30);
    }
}
