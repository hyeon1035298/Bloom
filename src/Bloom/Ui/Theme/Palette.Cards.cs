using System;
using System.Windows.Media;
using Bloom.Core;

namespace Bloom.Ui;

/// How much of the glass comes through the cards on it: as much as the style gives at the glass transparency the user set
/// (GlassLook.CardShare), or as much as they chose (Settings.CardTransparency) while what is on a card can be read.
internal sealed partial class Palette
{
    /// The least contrast the AIs' own colours keep on a card, and the least of a card's fill there is, so that it stays
    /// one.
    private const double MarkLeast = 2.85;
    private const byte SolidLeast = 0x33;

    private byte cardAlpha; // the style's own (Default, Glass)

    /// The faint words lie on the bare glass too, as those of a home block with no plate do (HomeSheet.FaintOnGlass).
    public bool FaintOnGlass
    {
        get;
        set
        {
            if (value == field) return;
            field = value;
            FollowGlass();
        }
    }

    /// The cards follow the glass (설정 > 성능 > 유리 투명도) and what the user chose for them.
    public void FollowGlass() => FollowGlass(GlassLook.Window(Dark), Theme.Acrylic ? Settings.Current.CardTransparency : null);

    /// `clear`: the cards' transparency the user chose, percent.
    internal void FollowGlass(GlassLook look, int? clear = null)
    {
        if (ContrastTheme) return;
        byte own = OwnSolid(look);
        Card.Color = Card.Color with { A = clear is { } percent ? Math.Max(Solidity(percent), LeastSolid(look, own)) : own };
        if (paneIsCard) Pane.Color = Card.Color;
        ReadOver(look);
    }

    /// The cards' transparency without a choice of the user's, and the most there is to choose, percent.
    public (int Own, int Most) CardClear
    {
        get
        {
            var look = GlassLook.Window(Dark);
            byte own = OwnSolid(look);
            int most = (int)(100 * (255 - LeastSolid(look, own)) / 255.0);
            return (Math.Min(most, (int)Math.Round(100 * (255 - own) / 255.0)), most);
        }
    }

    private byte OwnSolid(GlassLook look) => (byte)Math.Round(cardAlpha * look.CardShare);

    private static byte Solidity(int clear) => (byte)Math.Round(255 * (100 - Math.Clamp(clear, 0, 100)) / 100.0);

    /// How solid a card has to stay for the AIs' colours to be told on what lies on it, over the window behind that is the
    /// hardest on them; no more than the style's own.
    private byte LeastSolid(GlassLook look, byte own)
    {
        var glass = GlassAt(look);
        int least = Math.Min(own, SolidLeast), most = own;
        while (least < most)
        {
            int mid = (least + most) / 2;
            if (Told((byte)mid)) most = mid;
            else least = mid + 1;
        }
        return (byte)least;

        bool Told(byte alpha)
        {
            var ground = Layered.Over(Layered.Over(glass, Card.Color with { A = alpha }), Tile.Color);
            foreach (var mark in (ReadOnlySpan<SolidColorBrush>)[Claude, ChatGpt, Gemini])
                if (Accents.Contrast(mark.Color, ground) < MarkLeast) return false;
            return true;
        }
    }
}
