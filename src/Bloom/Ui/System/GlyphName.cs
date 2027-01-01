using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// A low row's glyph beside its name.
internal sealed class GlyphName : DockPanel
{
    private const double GlyphSize = 17;

    private readonly TextBlock glyph = Theme.Glyph(' ', GlyphSize, Theme.P.TileOff), name = Theme.T("", PcText.Window.Name, Theme.P.Text);

    public GlyphName()
    {
        Children.Add(new Border { Width = SystemLines.Picture, Margin = new Thickness(0, 0, SystemLines.PictureGap, 0), Child = glyph });
        Children.Add(name);
        IsHitTestVisible = false; // the row it is on is pressed
    }

    /// `lit`: it is the one in use. `off`: there is nothing to press.
    public void Show(char glyph, string name, bool lit = false, bool off = false)
    {
        var p = Theme.P;
        this.glyph.Text = glyph.ToString();
        this.glyph.Foreground = lit ? p.Text : p.TileOff;
        this.name.Text = name;
        this.name.Foreground = off ? p.TextFaint : p.Text;
    }
}
